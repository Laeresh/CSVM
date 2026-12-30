using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using CSVM.Mech3.Files;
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

        // Wave 1 first, then waves 2 and 3 as the reserve's stages 0 and 1. The stats-only flight carries its ratings, valued a Regular.
        Assert.Equal(new[] { (EnemyWave.Initial, SkillTier.Veteran, 0), (EnemyWave.Initial, SkillTier.Veteran, 0), (EnemyWave.Reserve, SkillTier.Ace, 0), (EnemyWave.Reserve, SkillTier.Regular, 1) },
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
    public void PlacedTargets_WithNoFlights_TakeTheGeneratedSortieAlong_AtTheirIdsAndFlyingHeight()
    {
        var contract = new Contract(1, JobType.Strike, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3");
        var markers = new[] { new ScenarioMarker(ScenarioMarkerKind.Target, 7000, -2000), new ScenarioMarker(ScenarioMarkerKind.Target, 7400, -2400, MissionGenerator.FlakPrefab) };
        var scenario = new Scenario("Moved", "C3", null, JobType.Strike, string.Empty, ScenarioPlacement.Here, null, Array.Empty<string?>(), markers,
            Array.Empty<ScenarioFlight>(), ReserveTrigger.HalfFirstWaveDown, null, null, Array.Empty<ScenarioFlight>(), null, null);
        var plain = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes)!;
        var spec = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, scenario: scenario)!;

        Assert.Equal(new[] { ("supply_dump", 7000f, -2000f), (MissionGenerator.FlakPrefab, 7400f, -2400f) }, spec.Targets.Select(t => (t.Prefab, t.X, t.Z)));

        // The centre flies at its nearest ground candidate's height, and the generated start and enemies move with it.
        Assert.Equal(new Vector3(7200f, 400f, -2200f), spec.Centre);
        Assert.Equal((7200d, -2200d), CSVM.UI.Menu.Original.ScenarioEditorScreen.Hub(scenario));
        var move = new Vector3(spec.Centre.X - plain.Centre.X, 0f, spec.Centre.Z - plain.Centre.Z);
        Assert.True((plain.PlayerStart + move).IsEqualApprox(spec.PlayerStart));
        Assert.Equal(plain.Enemies.Count, spec.Enemies.Count);
        Assert.All(plain.Enemies.Zip(spec.Enemies), p => Assert.True((p.First.Position + move).IsEqualApprox(p.Second.Position), $"{p.First.Position} + {move} != {p.Second.Position}"));
    }

    [Fact]
    public void AStartOnTheCentre_StillPutsItsAlliesBehindIt()
    {
        var contract = new Contract(1, JobType.Strike, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3");
        var markers = new[]
        {
            new ScenarioMarker(ScenarioMarkerKind.Start, 7200, -2200, Heading: 90), new ScenarioMarker(ScenarioMarkerKind.Target, 7000, -2000),
            new ScenarioMarker(ScenarioMarkerKind.Target, 7400, -2400),
        };
        var scenario = new Scenario("Hub", "C3", null, JobType.Strike, string.Empty, ScenarioPlacement.Here, null, Array.Empty<string?>(), markers,
            Array.Empty<ScenarioFlight>(), ReserveTrigger.HalfFirstWaveDown, null, null, new[] { new ScenarioFlight("Fury", 2, "British", 1, SkillTier.Veteran, null) }, null, null);
        var spec = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, scenario: scenario)!;
        Assert.Equal(2, spec.ThirdParties.Count);
        Assert.All(spec.ThirdParties, f => Assert.True(f.Position.DistanceTo(spec.PlayerStart) > 250f, $"{f.Position} on {spec.PlayerStart}"));
    }

    [Fact]
    public void EntryMarkers_BringTheirWavesIn_AndAStartTakesItsHeadingAndHeight()
    {
        var contract = new Contract(1, JobType.ClientDefence, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3");
        var markers = new[]
        {
            new ScenarioMarker(ScenarioMarkerKind.Start, 500, 3000, Heading: 90, Height: 650),
            new ScenarioMarker(ScenarioMarkerKind.Entry, 10500, -500),
            new ScenarioMarker(ScenarioMarkerKind.Entry, 500, 9500, Heading: 180, Height: 900, Wave: 3),
        };
        var scenario = new Scenario("Raid", "C3", null, JobType.ClientDefence, string.Empty, ScenarioPlacement.Here, null, Array.Empty<string?>(), markers,
            new[] { new ScenarioFlight("Kestrel", 2, null, 1, SkillTier.Regular, null), new ScenarioFlight("Fury", 1, null, 3, SkillTier.Regular, null) },
            ReserveTrigger.HalfFirstWaveDown, null, null, Array.Empty<ScenarioFlight>(), null, null);
        var spec = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, scenario: scenario)!;

        // Compass 90 is east, +X: the spawn yaw -90.
        Assert.Equal(new Vector3(500f, 650f, 3000f), spec.PlayerStart);
        Assert.Equal(-90f, spec.PlayerHeadingDeg);

        // Wave 1 abreast across its line to the hull, past the raid's head start, so it stands where placed; wave 3 is reserve stage 0.
        var hull = spec.Client!.Value.Position;
        var first = spec.Enemies.Where(e => e.Wave == EnemyWave.Initial).ToList();
        Assert.Equal(new[] { (10500f, -400f), (10500f, -600f) }, first.Select(e => (MathF.Round(e.Position.X), MathF.Round(e.Position.Z))));
        Assert.All(first, e => Assert.Equal(MissionGenerator.HeadingTo(e.Position, hull), e.HeadingDeg, 3));
        var reserve = Assert.Single(spec.Enemies, e => e.Wave == EnemyWave.Reserve);
        Assert.Equal((new Vector3(500f, 900f, 9500f), -180f, 0), (reserve.Position, reserve.HeadingDeg, reserve.Stage));
    }

    [Fact]
    public void EachHostileFlight_PatrolsItsRing_OrTheWorldNetItNames_PastItsEntry()
    {
        var contract = new Contract(1, JobType.ClientDefence, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3");
        var markers = new[] { new ScenarioMarker(ScenarioMarkerKind.Entry, 10500, -500), new ScenarioMarker(ScenarioMarkerKind.Entry, 500, 9500, Wave: 2) };
        var scenario = new Scenario("Rings", "C3", null, JobType.ClientDefence, string.Empty, ScenarioPlacement.Here, null, Array.Empty<string?>(), markers,
            new[]
            {
                new ScenarioFlight("Kestrel", 2, null, 1, SkillTier.Regular, null),
                new ScenarioFlight("Fury", 1, null, 1, SkillTier.Regular, null, Ring: 0),
                new ScenarioFlight("Fury", 1, null, 2, SkillTier.Regular, null, Net: "ne0001"),
                new ScenarioFlight("Kestrel", 1, null, 2, SkillTier.Regular, null, Ring: 450, Engage: 1200, Leash: 2500),
            },
            ReserveTrigger.HalfFirstWaveDown, null, null, Array.Empty<ScenarioFlight>(), null, null);
        var spec = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, scenario: scenario)!;

        // An unset ring is the default; a named net keeps the default ring as its fallback where the world lacks that net.
        Assert.Equal(new (string?, float)[] { (null, Scenario.DefaultRing), (null, Scenario.DefaultRing), (null, 0f), ("ne0001", Scenario.DefaultRing), (null, 450f) },
            spec.Enemies.Take(5).Select(e => (e.Route, e.Ring)));

        // A patrolling flight engages and turns back at its own ranges, else the defaults; a flight with no patrol is never leashed.
        Assert.Equal(new (float, float)[] { (2000f, 3000f), (2000f, 3000f), (2000f, 0f), (2000f, 3000f), (1200f, 2500f) },
            spec.Enemies.Take(5).Select(e => (Opposition.EngageOf(e, 1f), e.Leash)));

        // On a career night the default engage range shortens with the sortie's sight, and the author's 1200 m stands.
        Assert.Equal(new[] { 1200f, 1200f, 1200f, 1200f, 1200f }, spec.Enemies.Take(5).Select(e => Opposition.EngageOf(e, 0.6f)));
        Assert.Equal(new[] { 0f, 0f, 0f, 0f, 1200f }, spec.Enemies.Take(5).Select(e => e.Engage));

        // Placed at its wave's entry, every plane rings its spawn: a reserve so placed does not fly in to the centre.
        Assert.All(spec.Enemies.Take(5), e => Assert.True(e.AtEntry));

        // A preset's flights keep the generated behaviour: no ring.
        var preset = UniqueContracts.ScenarioOf(InstantAction.Presets[0]);
        Assert.All(preset.Enemies, f => Assert.True(f.Ring == 0 && f.Leash == null));
    }

    [Fact]
    public void OffNet_IsTheFlatDistanceToTheNearestEdge()
    {
        var net = new AiNet
        {
            Id = -1,
            Name = "line",
            Nodes = new[] { new AiNetNode(new Vector3(0f, 400f, 0f), Array.Empty<float>()), new AiNetNode(new Vector3(1000f, 400f, 0f), Array.Empty<float>()) },
            Edges = new[] { (0, 1) },
        };

        Assert.Equal(300f, Opposition.OffNet(net, new Vector3(500f, 2000f, 300f)), 3);
        Assert.Equal(500f, Opposition.OffNet(net, new Vector3(1300f, 0f, -400f)), 3);
    }

    [Fact]
    public void PlacedRoutes_AreTheWaypointsAndCheckpoints_EachAPrimaryInOrder()
    {
        // A patrol's waypoints come before its waves, and its first wave waits on their legs.
        var patrol = new Scenario("Beat", "C3", null, JobType.Patrol, string.Empty, ScenarioPlacement.Here, null, Array.Empty<string?>(),
            new[] { new ScenarioMarker(ScenarioMarkerKind.Start, 0, 6000), new ScenarioMarker(ScenarioMarkerKind.Waypoint, 0, 2000), new ScenarioMarker(ScenarioMarkerKind.Waypoint, 4000, 0) },
            new[] { new ScenarioFlight("Kestrel", 2, null, 1, SkillTier.Regular, null) }, ReserveTrigger.HalfFirstWaveDown, null, null, Array.Empty<ScenarioFlight>(), null, null);
        var spec = MissionGenerator.Generate(new Contract(1, JobType.Patrol, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3"), Catalogue(), 1, Tunes, scenario: patrol)!;
        Assert.Equal(new[] { (0f, 2000f), (4000f, 0f) }, spec.Waypoints.Select(w => (w.X, w.Z)));
        Assert.Equal(new[] { (ObjectiveKind.ReachWaypoint, 0), (ObjectiveKind.ReachWaypoint, 1), (ObjectiveKind.DestroyWave, -1) }, spec.Objectives.Select(o => (o.Kind, o.Site)));
        Assert.Equal(new[] { 0, 1 }, spec.Enemies.Select(e => e.Leg));

        // A waypoint on top of the start makes no leg; its group waits at the waypoint, never at NaN.
        var stacked = patrol with { Markers = new[] { new ScenarioMarker(ScenarioMarkerKind.Start, 0, 6000), new ScenarioMarker(ScenarioMarkerKind.Waypoint, 0, 6000), new ScenarioMarker(ScenarioMarkerKind.Waypoint, 4000, 0) } };
        var onTop = MissionGenerator.Generate(new Contract(1, JobType.Patrol, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3"), Catalogue(), 1, Tunes, scenario: stacked)!;
        Assert.All(onTop.Enemies, e => Assert.True(float.IsFinite(e.Position.X) && float.IsFinite(e.Position.Y) && float.IsFinite(e.Position.Z), $"{e.Position}"));

        // A smuggling run's checkpoints in file order, the drop last whatever its place in the file.
        var run = patrol with
        {
            Job = JobType.Smuggling,
            Enemies = Array.Empty<ScenarioFlight>(),
            Markers = new[] { new ScenarioMarker(ScenarioMarkerKind.Drop, 9000, 0), new ScenarioMarker(ScenarioMarkerKind.Checkpoint, 3000, 0), new ScenarioMarker(ScenarioMarkerKind.Checkpoint, 6000, 0) },
        };
        var smuggling = MissionGenerator.Generate(new Contract(1, JobType.Smuggling, EmployerKind.Pirate, 3, 1000, 0, 5, 42, "C3"), Catalogue(), 1, Tunes, scenario: run)!;
        Assert.Equal(new[] { 3000f, 6000f, 9000f }, smuggling.Waypoints.Select(w => w.X));
        Assert.Equal(new[] { 0, 1, 2 }, smuggling.Objectives.Select(o => o.Site));
        Assert.All(smuggling.Waypoints, w => Assert.Equal(400f, w.Y));

        // A recon's generated nets and flak follow their checkpoint by index onto the placed ones, the leaving still its last primary.
        var recon = run with { Job = JobType.Recon, Markers = new[] { new ScenarioMarker(ScenarioMarkerKind.Checkpoint, 3000, 0), new ScenarioMarker(ScenarioMarkerKind.Checkpoint, 9000, 0) } };
        var contract = new Contract(1, JobType.Recon, EmployerKind.Militia, 5, 1000, 0, 5, 42, "C3");
        var drawn = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes)!;
        var flown = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, scenario: recon)!;
        Assert.True(drawn.Waypoints.Count > 2 && drawn.Targets.Count > 0, "the drawn recon has more checkpoints than the placed one, and flak");
        Assert.Equal(new[] { (ObjectiveKind.ReachWaypoint, 0), (ObjectiveKind.ReachWaypoint, 1), (ObjectiveKind.LeaveArea, -1) }, flown.Objectives.Select(o => (o.Kind, o.Site)));
        Assert.All(flown.Enemies, e => Assert.InRange(e.Net, 0, 1));
        Assert.All(drawn.Targets.Zip(flown.Targets), t => Assert.Equal(
            new Vector2(t.First.X - drawn.Waypoints[t.First.Site].X, t.First.Z - drawn.Waypoints[t.First.Site].Z).Length(),
            new Vector2(t.Second.X - flown.Waypoints[t.Second.Site].X, t.Second.Z - flown.Waypoints[t.Second.Site].Z).Length(), 1));
    }

    [Fact]
    public void LaterWaves_AreStagesByRank_AndAMissingWaveLeavesNoGap()
    {
        var flights = new[] { new ScenarioFlight("Kestrel", 1, null, 4, SkillTier.Ace, null), new ScenarioFlight("Fury", 2, null, 1, SkillTier.Rookie, null), new ScenarioFlight("Fury", 1, null, 2, SkillTier.Rookie, null) };
        var scenario = new Scenario("Gap", "C3", null, JobType.Patrol, string.Empty, ScenarioPlacement.Generated, null, Array.Empty<string?>(), Array.Empty<ScenarioMarker>(),
            flights, ReserveTrigger.HalfFirstWaveDown, null, null, Array.Empty<ScenarioFlight>(), null, null);
        Assert.Equal(new[] { (EnemyWave.Initial, 0), (EnemyWave.Initial, 0), (EnemyWave.Reserve, 0), (EnemyWave.Reserve, 1) }, ScenarioMission.Flights(scenario, Tunes).Select(f => (f.Wave, f.Stage)));

        // A wave's own trigger lands on its stage, its counted wave as a stage too. A wave with none, as in an old file, keeps the scenario's.
        var contract = new Contract(1, JobType.Patrol, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3");
        Assert.Empty(MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, AceNames.None, scenario: scenario)!.StageJoins);
        var own = scenario with { Waves = new[] { new ScenarioWave(4, WaveJoinWhen.WaveAllDown, AfterWave: 2) } };
        Assert.Equal(new StageJoin?[] { null, new(WaveJoinWhen.WaveAllDown, 0, 0) }, MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, AceNames.None, scenario: own)!.StageJoins);
    }

    [Fact]
    public void AStatsFlight_IsValuedAtTheTierItsMeanRatingFliesNearest()
    {
        // The tiers fly 1, 3, 7 and 9 once their difficulty shifts them; a tie takes the higher tier.
        static AiSkillVector All(int r) => new()
        {
            DareDevil = r, NaturalTouch = r, SixthSense = r, DeadEye = r, QuickDraw = r, SteadyHand = r, StunRecovery = r, Talker = r, Constitution = r,
        };
        Assert.Equal(
            new[] { SkillTier.Rookie, SkillTier.Rookie, SkillTier.Regular, SkillTier.Regular, SkillTier.Regular, SkillTier.Veteran, SkillTier.Veteran, SkillTier.Veteran, SkillTier.Ace, SkillTier.Ace },
            Enumerable.Range(0, 10).Select(r => ScenarioMission.TierOf(All(r))));

        // A rating left out counts at the airframe's own 4, a quick draw's at 2. Those two leave the mean just under 4, and a 9 tips it only on the quick draw.
        Assert.Equal(SkillTier.Regular, ScenarioMission.TierOf(default));
        Assert.Equal(SkillTier.Regular, ScenarioMission.TierOf(new AiSkillVector { DeadEye = 9 }));
        Assert.Equal(SkillTier.Regular, ScenarioMission.TierOf(new AiSkillVector { DeadEye = 0 }));
        Assert.Equal(SkillTier.Veteran, ScenarioMission.TierOf(new AiSkillVector { QuickDraw = 9 }));
        Assert.Equal(SkillTier.Regular, ScenarioMission.TierOf(new AiSkillVector { DeadEye = 9, StunRecovery = 5 }));
        Assert.Equal(SkillTier.Veteran, ScenarioMission.TierOf(new AiSkillVector { DeadEye = 9, StunRecovery = 6 }));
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
        Assert.Equal((fury, EnemyWave.Reserve, SkillTier.Regular, "Black Swan"), (ace.Airframe, ace.Wave, ace.Skill, ace.Livery));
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
        var none = new Dictionary<int, (float, int, int)>();
        Dictionary<int, (float, int, int)> Joined(float at, int targets, int alerts) => new() { [0] = (at, targets, alerts) };
        var spec = MissionGenerator.Generate(new Contract(1, JobType.Patrol, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3"), Catalogue(), 1, Tunes)!;

        // Timed: stage 0 at the delay from the start, stage 1 at the delay from stage 0's join or with stage 0 all down.
        var timed = spec with { ReserveTrigger = ReserveTrigger.TimeElapsed, ReserveDelaySeconds = 60 };
        Assert.False(CareerSorties.StageDue(timed, 0, Downs(0, 0), none, 59f, 0, 0));
        Assert.True(CareerSorties.StageDue(timed, 0, Downs(0, 0), none, 60f, 0, 0));
        Assert.False(CareerSorties.StageDue(timed, 1, Downs(2, 0), Joined(60f, 0, 0), 119f, 0, 0));
        Assert.True(CareerSorties.StageDue(timed, 1, Downs(2, 0), Joined(60f, 0, 0), 120f, 0, 0));
        Assert.True(CareerSorties.StageDue(timed, 1, Downs(0, 2), Joined(60f, 0, 0), 61f, 0, 0));

        // Half down: stage 1 counts stage 0's planes, not the first wave's.
        var half = spec with { ReserveTrigger = ReserveTrigger.HalfFirstWaveDown };
        Assert.True(CareerSorties.StageDue(half, 0, Downs(1, 0), none, 0f, 0, 0));
        Assert.False(CareerSorties.StageDue(half, 1, Downs(2, 0), Joined(10f, 0, 0), 20f, 0, 0));
        Assert.True(CareerSorties.StageDue(half, 1, Downs(2, 1), Joined(10f, 0, 0), 20f, 0, 0));

        // A target or an alert counts only when it comes after the stage before joined.
        var strike = spec with { ReserveTrigger = ReserveTrigger.FirstTargetDestroyed };
        Assert.False(CareerSorties.StageDue(strike, 1, Downs(2, 1), Joined(10f, 1, 0), 20f, 1, 0));
        Assert.True(CareerSorties.StageDue(strike, 1, Downs(0, 0), Joined(10f, 1, 0), 20f, 2, 0));
        var smuggling = spec with { ReserveTrigger = ReserveTrigger.Alert };
        Assert.False(CareerSorties.StageDue(smuggling, 1, Downs(2, 1), Joined(10f, 0, 1), 20f, 0, 1));
        Assert.True(CareerSorties.StageDue(smuggling, 1, Downs(0, 0), Joined(10f, 0, 1), 20f, 0, 2));

        // Past stage 0 the stage before all down releases on every trigger; stage 0 keeps the old rule.
        Assert.All(new[] { strike, smuggling, half, timed }, m => Assert.True(CareerSorties.StageDue(m, 1, Downs(0, 2), Joined(10f, 1, 1), 11f, 1, 1)));
        Assert.False(CareerSorties.StageDue(strike, 0, Downs(2, 0), none, 1f, 0, 0));
        Assert.False(CareerSorties.StageDue(smuggling, 0, Downs(2, 0), none, 1f, 0, 0));

        // A stage waits for the one before to have joined.
        Assert.False(CareerSorties.StageDue(timed, 1, Downs(2, 2), none, 1000f, 0, 0));
    }

    [Fact]
    public void AWaveWithItsOwnTrigger_CountsFromTheStart_AndWaitsOnlyForTheWaveItNames()
    {
        EnemyFlight Plane(EnemyWave wave, int stage = 0) => new(0, SkillTier.Regular, Vector3.Zero, 0f, null, wave, 0, Stage: stage);
        var all = new[] { Plane(EnemyWave.Initial), Plane(EnemyWave.Reserve), Plane(EnemyWave.Reserve, 1), Plane(EnemyWave.Reserve, 2) };
        (EnemyFlight, bool)[] Downs(params int[] down) => all.Select((f, i) => (f, down.Contains(i))).ToArray();
        var none = new Dictionary<int, (float, int, int)>();
        var spec = MissionGenerator.Generate(new Contract(1, JobType.Patrol, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3"), Catalogue(), 1, Tunes)! with
        {
            ReserveTrigger = ReserveTrigger.HalfFirstWaveDown,
            StageJoins = new StageJoin?[] { new(WaveJoinWhen.MissionStart), new(WaveJoinWhen.MissionStart), new(WaveJoinWhen.WaveAllDown, AfterStage: 1) },
        };

        // Two waves at the mission start are due on the first step together; the one after wave 3 waits for it to join and fall.
        Assert.True(CareerSorties.StageDue(spec, 0, Downs(), none, 0f, 0, 0));
        Assert.True(CareerSorties.StageDue(spec, 1, Downs(), none, 0f, 0, 0));
        Assert.False(CareerSorties.StageDue(spec, 2, Downs(0, 1), none, 500f, 0, 0));
        var joined = new Dictionary<int, (float, int, int)> { [0] = (0f, 0, 0), [1] = (0f, 0, 0) };
        Assert.False(CareerSorties.StageDue(spec, 2, Downs(0, 1), joined, 500f, 0, 0));
        Assert.True(CareerSorties.StageDue(spec, 2, Downs(2), joined, 500f, 0, 0));

        // A timed wave counts from the start, not from any wave's join; a half-down counts the first wave as stage -1.
        var timed = spec with { StageJoins = new StageJoin?[] { null, new(WaveJoinWhen.TimeElapsed, 30), new(WaveJoinWhen.WaveHalfDown) } };
        Assert.False(CareerSorties.StageDue(timed, 1, Downs(), none, 29f, 0, 0));
        Assert.True(CareerSorties.StageDue(timed, 1, Downs(), none, 30f, 0, 0));
        Assert.True(CareerSorties.StageDue(timed, 2, Downs(0), none, 1f, 0, 0));
        Assert.False(CareerSorties.StageDue(timed, 0, Downs(), none, 1f, 0, 0));
    }

    [Fact]
    public void ItsZeppelinsAndAllies_FlyOnTheCareersHullsAndSupport_AndTheBriefingShowsItsWords()
    {
        // An assault's hull starts at its `at`, and the generated sortie moves with it; the allies fly as the gang's support, costing nothing.
        var contract = new Contract(1, JobType.ZeppelinAssault, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3");
        var scenario = new Scenario("Sky Hook", "C3", null, JobType.ZeppelinAssault, "Line one.\n\nLine two.", ScenarioPlacement.Generated, null, Array.Empty<string?>(),
            Array.Empty<ScenarioMarker>(), Array.Empty<ScenarioFlight>(), ReserveTrigger.HalfFirstWaveDown, null, new ScenarioZeppelin(null, (2500, 1500)),
            new[] { new ScenarioFlight("Fury", 2, "British", 1, SkillTier.Veteran, null) }, new ScenarioZeppelin(null, null), null);
        var plain = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes)!;
        var spec = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, scenario: scenario)!;
        var move = new Vector3(2000f, 0f, 2000f);
        Assert.Equal(new Vector3(2500f, 300f, 1500f), spec.EnemyZeppelin!.Value.Position);
        Assert.True((plain.Centre + move).IsEqualApprox(spec.Centre));
        Assert.All(plain.Enemies.Zip(spec.Enemies), p => Assert.True((p.First.Position + move).IsEqualApprox(p.Second.Position)));
        Assert.Equal(plain.Spent, spec.Spent);
        Assert.Equal(2, spec.ThirdParties.Count);
        Assert.All(spec.ThirdParties, f => Assert.Equal((Flight.Weapons.AimAssist.PlayerTeam, EnemyWave.Third, ThirdParty.Support, "British", 0f, false),
            (f.Team, f.Wave, f.Party, f.Livery, f.Arrives, f.Ace)));

        // The assault's hull is also the client's, so no allied zeppelin flies. On a patrol with the gang's Pandora moored apart it is
        // the client's hull, held at its `at`.
        Assert.Null(spec.Client);
        var pandora = new ZeppelinSite(new Vector3(-4000f, 200f, 0f), 0f, "HomeNet", SiteCatalogue.PandoraNode, "IA1", null);
        var patrol = MissionGenerator.Generate(contract with { Job = JobType.Patrol }, Catalogue(pandora), 1, Tunes,
            scenario: scenario with { Job = JobType.Patrol, EnemyZeppelin = null, AllyZeppelin = new ScenarioZeppelin(null, (100, 200)) })!;
        Assert.Equal(new Vector3(100f, 300f, 200f), patrol.Client!.Value.Position);

        // The briefing names the scenario and gives its author's lines after the title.
        Assert.Equal(new[] { "Sky Hook", "Line one.", "Line two." }, CareerBriefing.Lines(spec).Skip(1).Take(3));
        Assert.DoesNotContain("Sky Hook", CareerBriefing.Lines(plain));
    }

    [Fact]
    public void ABaseDefencesGangHullSetElsewhere_TakesTheRaidWithIt()
    {
        var pandora = new ZeppelinSite(new Vector3(-4000f, 200f, 0f), 0f, "HomeNet", SiteCatalogue.PandoraNode, "IA1", null);
        var contract = new Contract(1, JobType.Defence, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3");
        var scenario = new Scenario("Hold", "C3", null, JobType.Defence, string.Empty, ScenarioPlacement.Generated, null, Array.Empty<string?>(), Array.Empty<ScenarioMarker>(),
            Array.Empty<ScenarioFlight>(), ReserveTrigger.HalfFirstWaveDown, null, null, Array.Empty<ScenarioFlight>(), null, new ScenarioZeppelin(null, null));
        var home = CareerSorties.Generate("C3", contract, Catalogue(pandora), 1, scenario: scenario)!;
        var moved = CareerSorties.Generate("C3", contract, Catalogue(pandora), 1, scenario: scenario with { GangZeppelin = new ScenarioZeppelin(null, (-1000, 3000)) })!;
        Assert.Equal((-1000f, 3000f), (moved.Zeppelin!.Value.Position.X, moved.Zeppelin!.Value.Position.Z));
        Assert.True((home.Centre + new Vector3(3000f, 0f, 3000f)).IsEqualApprox(moved.Centre), $"{home.Centre} -> {moved.Centre}");
    }

    // UniqueContractsTests' catalogue: three fixed nets on a 500 m grid at 400 m altitude, and the hull every world's IA1 arms.
    internal static SiteCatalogue Catalogue(params ZeppelinSite[] more)
    {
        var nets = Enumerable.Range(0, 3).Select(n => new AiNet
        {
            Id = n + 1,
            Name = $"Route{n}",
            Nodes = Enumerable.Range(0, 6).Select(i => new AiNetNode(new Vector3((n * 3000f) + (i * 500f), 400f, -i * 500f), new float[0])).ToList(),
            Edges = Enumerable.Range(0, 5).Select(i => (i, i + 1)).ToList(),
        });
        var hull = new ZeppelinSite(new Vector3(500f, 300f, -500f), 90f, "HullNet", SiteCatalogue.ClientFallbackNode, "IA1", null);
        return SiteCatalogue.Build(nets, new SpawnPoint[0], more.Prepend(hull).ToArray());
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
            return (Airframe: airframe, Skill: skill, Value: (int)Math.Round(MissionGenerator.PlaneValue(airframe) * Tunes.Contracts.SkillFactors[(int)skill]),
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
            JobType.Exhibition => new[] { new MissionObjective(ObjectiveKind.FlyZones, true) },
            _ => new[] { new MissionObjective(ObjectiveKind.DestroyWave, true) },
        };
        return spec with
        {
            Enemies = enemies,
            Objectives = objectives,
            ReserveTrigger = ReserveTrigger.HalfFirstWaveDown,
            Spent = enemies.Sum(e => e.Value) + (spec.EnemyZeppelin != null ? Tunes.Contracts.ZeppelinHullValue : 0),
        };
    }
}
