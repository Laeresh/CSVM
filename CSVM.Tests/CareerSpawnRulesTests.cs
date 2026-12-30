using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Where a sortie's enemies may start (<see cref="MissionGenerator.ClearSpawns"/>). No plane live at the start stands in the
/// bubble round the gang's launch or the cone off its tail. A raid's first wave comes on a flank, held out for the gang's head start.
/// Bounty hunters fan on an arc behind the flight.</summary>
public class CareerSpawnRulesTests
{
    private static readonly CareerTunes Tunes = CareerTunes.Default;

    [Fact]
    public void EveryJobsFirstWave_StartsClearOfTheBubbleAndTheTailCone()
    {
        int checkedJobs = 0;
        foreach (var job in Enum.GetValues<JobType>().Where(j => j != JobType.Duel))
        {
            for (ulong seed = 1; seed <= 150; seed++)
            {
                var spec = MissionGenerator.Generate(Contract(job, 1 + (int)(seed % 5), seed), Catalogue(), 3);
                if (spec == null)
                {
                    continue;
                }

                checkedJobs++;
                // A later leg's group is not live at the start, nor a recon's sleeping net, as ClearSpawns has it.
                Assert.All(spec.Enemies.Where(e => e.Wave == EnemyWave.Initial && e.Leg <= 0 && e.Net < 0), e => AssertClear(e, spec.PlayerStart, spec.PlayerHeadingDeg, $"{job} seed {seed}",
                    guard: !MissionGenerator.IsRaid(job) && Flat(e.Position - spec.Centre).Length() <= Tunes.DefenderRing + 1f));
            }
        }

        Assert.True(checkedJobs >= 7 * 150, $"{checkedJobs} sorties generated");
    }

    [Theory]
    [InlineData(JobType.Defence)]
    [InlineData(JobType.ClientDefence)]
    [InlineData(JobType.Escort)]
    [InlineData(JobType.GroundDefence)]
    [InlineData(JobType.TrainDefence)]
    public void ARaidsFirstWave_ComesOnAFlank_AndReachesTheCentreItsHeadStartAfterTheGang(JobType job)
    {
        for (ulong seed = 1; seed <= 150; seed++)
        {
            var spec = MissionGenerator.Generate(Contract(job, 1 + (int)(seed % 5), seed), Catalogue(), 3)!;
            float gang = Flat(spec.PlayerStart - spec.Centre).Length();
            var approach = Flat(spec.PlayerStart - spec.Centre).Normalized();
            var first = spec.Enemies.Where(e => e.Wave == EnemyWave.Initial).ToList();
            Assert.NotEmpty(first);
            Assert.All(first, e =>
            {
                var off = Flat(e.Position - spec.Centre);
                Assert.True(off.Length() >= gang + (Tunes.Contracts.RaidHeadStartSeconds * Tunes.Contracts.CruiseSpeed) - 1f, $"{job} seed {seed}: {off.Length():0} m out");
                float degrees = Mathf.RadToDeg(MathF.Acos(Math.Clamp(off.Normalized().Dot(approach), -1f, 1f)));
                Assert.True(degrees >= Tunes.Contracts.RaidArcDeg.Min - 15f, $"{job} seed {seed}: {degrees:0} degrees off the flight's approach");
                Assert.Equal(MissionGenerator.HeadingTo(e.Position, spec.Centre), e.HeadingDeg, 2);
            });
        }
    }

    [Fact]
    public void ALaunchFromTheMooring_IsClearedToo()
    {
        var spec = new MissionSpec
        {
            Job = JobType.ClientDefence,
            Threat = 3,
            Seed = 1,
            Centre = Vector3.Zero,
            PlayerStart = new Vector3(0f, 400f, Tunes.Contracts.StartDistance),
            PlayerHeadingDeg = 0f,
            WingmanSeats = 0,
            ReserveTrigger = ReserveTrigger.HalfFirstWaveDown,
            ReserveDelaySeconds = 0,
            Budget = 0,
            Spent = 0,
            Enemies = new[]
            {
                new EnemyFlight(0, SkillTier.Regular, new Vector3(4000f, 400f, 100f), 0f, null, EnemyWave.Initial, 0),
                new EnemyFlight(0, SkillTier.Regular, new Vector3(4000f, 400f, 2500f), 0f, null, EnemyWave.Initial, 0),
                new EnemyFlight(0, SkillTier.Regular, new Vector3(4000f, 400f, 0f), 0f, null, EnemyWave.Reserve, 0),
            },
            Targets = Array.Empty<TargetPlacement>(),
            Objectives = Array.Empty<MissionObjective>(),
        };
        var mooring = new Vector3(4000f, 400f, 0f);
        float heading = MissionGenerator.HeadingTo(mooring, spec.PlayerStart);

        var cleared = MissionGenerator.ClearSpawns(spec, mooring, heading);

        Assert.All(cleared.Enemies.Take(2), e => AssertClear(e, mooring, heading, "from the mooring"));
        Assert.Equal(spec.Enemies[2], cleared.Enemies[2]);
    }

    [Fact]
    public void ADuel_StandsHeadOn_AsPlaced()
    {
        for (ulong seed = 1; seed <= 50; seed++)
        {
            var spec = MissionGenerator.Generate(Contract(JobType.Duel, 3, seed), Catalogue(), 0)!;
            Assert.Equal(Tunes.Contracts.DuelDistance, spec.PlayerStart.DistanceTo(spec.Enemies[0].Position), 1);
        }
    }

    [Fact]
    public void BountyHunters_FanOnAnArcBehindTheFlight()
    {
        for (ulong seed = 1; seed <= 200; seed++)
        {
            var contract = Factions.Shipped.Assign(new Contract(1, JobType.Patrol, EmployerKind.Corporation, 4, 1000, 0, 5, seed), Tunes);
            var spec = MissionGenerator.Generate(contract, Catalogue(), 1)!;
            var hunters = MissionGenerator.WithThirdParties(spec, contract, heat: Heat.Max, tunes: Tunes with { Contracts = Tunes.Contracts with { HunterChanceAtMax = 1.0 } })
                .ThirdParties.Where(f => f.Team == InstantActionRuntime.EnemyTeam).ToList();
            Assert.NotEmpty(hunters);
            var tail = Flat(spec.PlayerStart - spec.Centre).Normalized();
            Assert.All(hunters, f =>
            {
                var off = Flat(f.Position - spec.PlayerStart);
                Assert.Equal(Tunes.Contracts.HunterDistance, off.Length(), 1);
                float degrees = Mathf.RadToDeg(MathF.Acos(Math.Clamp(off.Normalized().Dot(tail), -1f, 1f)));
                Assert.True(degrees <= Tunes.Contracts.HunterArcDeg + 0.1f, $"seed {seed}: {degrees:0} degrees off the tail");
            });
            if (hunters.Count > 1)
            {
                Assert.Equal(hunters.Count, hunters.Select(f => (MathF.Round(f.Position.X), MathF.Round(f.Position.Z))).Distinct().Count());
            }
        }
    }

    [Fact]
    public void AGuardNearTheLaunch_StaysOnItsRing_UnlessBehindTheFlight()
    {
        var ahead = new EnemyFlight(0, SkillTier.Regular, new Vector3(0f, 400f, 800f), 0f, null, EnemyWave.Initial, 0);
        var behind = ahead with { Position = new Vector3(0f, 400f, -800f) };
        var spec = new MissionSpec
        {
            Job = JobType.CargoRaid,
            Threat = 3,
            Seed = 1,
            Centre = Vector3.Zero,
            PlayerStart = new Vector3(0f, 400f, 1500f),
            PlayerHeadingDeg = 0f,
            WingmanSeats = 0,
            ReserveTrigger = ReserveTrigger.TimeElapsed,
            ReserveDelaySeconds = 0,
            Budget = 0,
            Spent = 0,
            Enemies = new[] { ahead, behind },
            Targets = Array.Empty<TargetPlacement>(),
            Objectives = Array.Empty<MissionObjective>(),
        };

        // Heading 0 noses down -Z: the guard at z 800 is 700 m ahead, the one at z -800 ahead beyond the centre.
        var cleared = MissionGenerator.ClearSpawns(spec, spec.PlayerStart, spec.PlayerHeadingDeg);
        Assert.Equal(spec.Enemies, cleared.Enemies);

        // Launched past the centre, the z 800 guard is behind the flight and slides round its ring out of the cone.
        var launch = new Vector3(0f, 400f, 300f);
        var moved = MissionGenerator.ClearSpawns(spec, launch, 0f);
        AssertClear(moved.Enemies[0], launch, 0f, "the guard behind", guard: true);
        Assert.Equal(800f, Flat(moved.Enemies[0].Position).Length(), 1);
        Assert.Equal(behind, moved.Enemies[1]);
    }

    private static void AssertClear(EnemyFlight e, Vector3 launch, float headingDeg, string what, bool guard = false)
    {
        var off = Flat(e.Position - launch);
        float h = Mathf.DegToRad(headingDeg);
        var tail = new Vector3(MathF.Sin(h), 0f, MathF.Cos(h));
        Assert.True(guard || off.Length() >= Tunes.Contracts.SpawnClearance, $"{what}: an enemy {off.Length():0} m from the launch");
        float degrees = Mathf.RadToDeg(MathF.Acos(Math.Clamp(off.Normalized().Dot(tail), -1f, 1f)));
        Assert.True(off.Length() >= Tunes.Contracts.TailConeDistance || degrees >= Tunes.Contracts.TailConeDeg,
            $"{what}: an enemy {off.Length():0} m out, {degrees:0} degrees off the tail");
    }

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);

    private static Contract Contract(JobType job, int threat, ulong seed) =>
        new(1, job, EmployerKind.Militia, threat, 1000, 0, 5, seed);

    // The ambush tests' three nets, with a mooring, a client hull, an enemy hull and a train's run.
    private static SiteCatalogue Catalogue()
    {
        var nets = new List<AiNet>();
        for (int n = 0; n < 3; n++)
        {
            nets.Add(new AiNet
            {
                Id = n + 1,
                Name = $"Route{n}",
                Nodes = Enumerable.Range(0, 6).Select(i => new AiNetNode(new Vector3((n * 3000f) + (i * 500f), 400f, -i * 500f), Array.Empty<float>())).ToList(),
                Edges = Enumerable.Range(0, 5).Select(i => (i, i + 1)).ToList(),
            });
        }

        return SiteCatalogue.Build(nets, Array.Empty<SpawnPoint>(), new[]
        {
            new ZeppelinSite(new Vector3(1000f, 130f, -2000f), 0f, "Net", SiteCatalogue.PandoraNode, "M04"),
            new ZeppelinSite(new Vector3(-3000f, 500f, 4000f), 0f, "IAZep", SiteCatalogue.ClientFallbackNode, CareerDirector.HostMission),
        }).WithTrain(_ => new TrainRun(0f, 6000f, new Vector3(2000f, 100f, 1000f), new Vector3(8000f, 100f, 1000f)));
    }
}
