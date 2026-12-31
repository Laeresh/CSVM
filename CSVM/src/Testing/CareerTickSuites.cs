using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>A career sortie's own step (<see cref="CareerDirector.Step"/>) over hand-written missions and aircraft, with no
/// world built. One suite holds the order its waves join in, the other what a step in which nothing happens allocates.</summary>
internal static class CareerTickSuites
{
    private const float Tick = 1f / 60f;

    [Suite("career-wave-order",
        "on one step of a career patrol that makes everything due at once, both reached legs' groups join first, then the two reserve stages "
        + "due, then the ambush, then the third party. A stage waiting on another's join comes a step after it, never on the same one, and a "
        + "stage whose own wave still flies keeps waiting")]
    internal static void WaveOrder(TestContext ctx)
    {
        var enemies = new[]
        {
            Enemy(EnemyWave.Initial, leg: 0), Enemy(EnemyWave.Initial, leg: 0), Enemy(EnemyWave.Ambush), Enemy(EnemyWave.Reserve, stage: 3),
            Enemy(EnemyWave.Reserve, stage: 2), Enemy(EnemyWave.Reserve, stage: 1), Enemy(EnemyWave.Reserve), Enemy(EnemyWave.Initial, leg: 2),
            Enemy(EnemyWave.Initial, leg: 1),
        };
        string[] names = { "leg 1", "leg 1 second", "ambush", "stage 3", "stage 2", "stage 1", "stage 0", "leg 3", "leg 2" };
        var mission = Mission(JobType.Patrol, enemies) with
        {
            Waypoints = new[] { new Vector3(3000f, 0f, 0f), new Vector3(3000f, 0f, 100f), new Vector3(30000f, 0f, 0f) },
            Objectives = new[] { new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: 2) },
            ThirdParties = new[] { Enemy(EnemyWave.Third) with { Arrives = 1f } },
            // Stages 0 and 1 count the first wave and 2 waits for all of stage 1. Stage 3 has no trigger of its own, so it follows stage 2 at once.
            ReserveDelaySeconds = 0,
            StageJoins = new StageJoin?[] { new(WaveJoinWhen.WaveHalfDown), new(WaveJoinWhen.WaveHalfDown), new(WaveJoinWhen.WaveAllDown, AfterStage: 1) },
        };
        Fly(ctx, mission, wingmen: 0, (career, captain) =>
        {
            var joined = new List<string>();
            var planes = career.Opposition.Enemies.Select(e => e.Aircraft).ToList();
            for (int i = 0; i < planes.Count; i++)
            {
                string name = names[i];
                planes[i].InertChanged += _ => joined.Add(name);
            }

            career.Opposition.ThirdParties[0].Aircraft.InertChanged += _ => joined.Add("third party");
            void Joins(string expected, string why)
            {
                string took = string.Join(", ", joined);
                joined.Clear();
                ctx.Check(took == expected, $"{why}: joined ({took}), expected ({expected})");
            }

            FlightController Plane(string name) => planes[Array.IndexOf(names, name)];
            career.Step(Tick);
            Joins("", "nothing is due on the first step");
            Plane("leg 1").DebugForceCrash();
            career.Step(Tick);
            Joins("", "one of the first wave's four down releases nothing");

            Plane("leg 1 second").DebugForceCrash();
            captain.WarpTo(new Vector3(3000f, 600f, 50f), 0f, 60f);
            career.Step(1f);
            Joins("leg 2, leg 3, stage 0, stage 1, ambush, third party", "two waypoints reached, half the first wave down and the third party's second passed, all on one step");
            ctx.Same(2, career.Site.Reached, $"both waypoints count on that step");
            career.Step(1f);
            Joins("", "stage 2 waits while stage 1 flies");

            Plane("stage 1").DebugForceCrash();
            career.Step(1f);
            Joins("stage 2", "stage 1 down brings stage 2 alone, since stage 3 was judged before it joined");
            career.Step(Tick);
            Joins("stage 3", "stage 3 follows on the next step");
            career.Step(1f);
            Joins("", "and nothing joins twice");
        });
    }

    [Suite("career-idle-tick",
        "a career sortie's step allocates no managed memory while nothing happens, on each of five jobs whose steps differ, with wingmen on "
        + "their orders, enemies on a ring and a leash, a recon net asleep, a smuggling run under its ceiling and a wave, an ambush and a third party waiting")]
    internal static void IdleTick(TestContext ctx)
    {
        foreach (var job in new[] { JobType.Patrol, JobType.Recon, JobType.Smuggling, JobType.TrainDefence, JobType.Duel })
        {
            var enemies = new List<EnemyFlight>
            {
                Enemy(EnemyWave.Initial), Enemy(EnemyWave.Initial) with { Ring = 800f, Leash = 3000f }, Enemy(EnemyWave.Ambush), Enemy(EnemyWave.Reserve),
                Enemy(EnemyWave.Reserve, stage: 1),
            };
            if (job == JobType.Recon)
            {
                enemies.Add(Enemy(EnemyWave.Initial) with { Net = 0 });
            }

            var waypoints = job is JobType.TrainDefence or JobType.Duel ? Array.Empty<Vector3>() : new[] { new Vector3(30000f, 0f, 0f) };
            var mission = Mission(job, enemies) with
            {
                Waypoints = waypoints,
                Objectives = new[]
                {
                    waypoints.Length > 0 ? new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: 0)
                        : new MissionObjective(job == JobType.TrainDefence ? ObjectiveKind.TrainSafe : ObjectiveKind.DestroyWave, true),
                    new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve), new MissionObjective(ObjectiveKind.DestroyAce, false),
                    new MissionObjective(ObjectiveKind.DestroyTargets, false),
                },
                ThirdParties = new[] { Enemy(EnemyWave.Third) with { Arrives = 9000f }, Enemy(EnemyWave.DoubleCross) },
            };
            Fly(ctx, mission, wingmen: 2, (career, captain) =>
            {
                career.Site.TrainState = () => (false, false);
                captain.WarpTo(new Vector3(0f, 60f, 9000f), 0f, 60f);
                career.GangFlight.Order(Bindings.FlightOrder.CoverMe, null);
                for (int i = 0; i < 600; i++)
                {
                    career.Step(Tick);
                }

                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 600; i++)
                {
                    career.Step(Tick);
                }

                long grew = GC.GetAllocatedBytesForCurrentThread() - before;
                ctx.Check(career.Ending == null && career.Opposition.Enemies.Count(e => e.Aircraft.Inert) == 3, $"{job}: the sortie flies on with its waves waiting");
                ctx.Same(0L, grew, $"{job}: managed bytes over 600 idle steps");
            });
        }
    }

    [Suite("career-guest-ceiling",
        "on a co-op host's smuggling run each person's plane raises an alert of its own once it has been over the ceiling for the whole grace, "
        + "the captain's and a guest's copy alike, and neither raises a second one by staying up. An AI wingman over the ceiling raises none")]
    internal static void GuestCeiling(TestContext ctx)
    {
        var mission = Mission(JobType.Smuggling, new[] { Enemy(EnemyWave.Reserve) }) with
        {
            Waypoints = new[] { new Vector3(60000f, 0f, 0f) },
            Objectives = new[] { new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: 0) },
        };
        Fly(ctx, mission, wingmen: 2, guestSeat: 2, flown: (career, captain) =>
        {
            var flight = career.GangFlight.Flying.ToList();
            ctx.Same(3, flight.Count, $"the flight is the captain, the wingman and the guest's copy");
            float grace = career.Tunes.SmuggleGrace;
            int steps = (int)MathF.Ceiling(grace / Tick);
            void Step(int count)
            {
                for (int i = 0; i < count; i++)
                {
                    career.Step(Tick);
                }
            }

            void Raises(string who, FlightController plane, int alerts)
            {
                int before = career.Site.Alerts;
                plane.WarpTo(new Vector3(0f, 2000f, 9000f), 0f, 60f);
                Step(steps - 2);
                ctx.Same(before, career.Site.Alerts, $"{who} over the ceiling raises nothing inside the {grace:0.#} s grace");
                Step(steps);
                ctx.Same(before + alerts, career.Site.Alerts, $"{who} over it past the grace raises {alerts}");
                plane.WarpTo(new Vector3(0f, 60f, 9000f), 0f, 60f);
                Step(2);
            }

            foreach (var plane in flight)
            {
                plane.WarpTo(new Vector3(0f, 60f, 9000f), 0f, 60f);
            }

            // Past every plane's launch grace, all of them under the ceiling.
            Step((int)MathF.Ceiling(career.Tunes.Sortie.SmuggleLaunchGrace / Tick) + 2);
            Raises("the captain", captain, 1);
            Raises("the AI wingman", flight[1], 0);
            Raises("the guest's copy", flight[2], 1);
        });
    }

    // One enemy aircraft of a wave, clear of the gang and of every other.
    private static EnemyFlight Enemy(EnemyWave wave, int leg = -1, int stage = 0) =>
        new(0, SkillTier.Regular, new Vector3((wave == EnemyWave.Initial ? -900f : -1800f) * (2 + leg), 600f, -9000f - (400f * stage)), 0f, null, wave, 0, Leg: leg, Stage: stage);

    private static MissionSpec Mission(JobType job, IReadOnlyList<EnemyFlight> enemies) => new()
    {
        Job = job,
        Threat = 3,
        Seed = 7,
        Centre = new Vector3(0f, 600f, 0f),
        PlayerStart = new Vector3(0f, 600f, 9000f),
        PlayerHeadingDeg = 0f,
        WingmanSeats = 0,
        Enemies = enemies,
        Targets = Array.Empty<TargetPlacement>(),
        Objectives = Array.Empty<MissionObjective>(),
        ReserveTrigger = ReserveTrigger.TimeElapsed,
        ReserveDelaySeconds = 9000,
        Budget = 0,
        Spent = 0,
    };

    // A director over the mission with every aircraft it asks for in the tree, none of them stepped: only the test moves one.
    private static void Fly(TestContext ctx, MissionSpec mission, int wingmen, Action<CareerDirector, FlightController> flown, int? guestSeat = null)
    {
        var contract = new Contract(0, mission.Job, EmployerKind.Corporation, mission.Threat, 1000, 0, 0, mission.Seed, "C2");
        var build = new CustomPlaneDef { Name = "Tick", Airframe = 5, Engine = 1 };
        var sortie = CareerSorties.SortieOf(contract, 1) with
        {
            Seats = Enumerable.Range(0, 1 + wingmen).Select(i => new CareerSeatSpec(i, build, new int[9], 0, null, Guest: i == guestSeat ? i : null)).ToList(),
        };
        var spec = SessionSpec.FromCareer(SessionSpec.Parse(Array.Empty<string>()), "C2", sortie, new[] { ctx.PlaneName });
        var livery = new LiveryResolver(spec.Aircraft, ctx.DataRoot);
        using var textures = new TextureArchive(ctx.ChapterTextures("C1"));
        var pool = new ProjectilePool(textures, null, null);
        ctx.Host.AddChild(pool);
        var roster = new FlightRoster(FlightRosterPolicy.From(spec, sight: 1f), livery, null!, ctx.Host,
            new AircraftAssemblyResources
            {
                PlanesGamez = ctx.Planes,
                StatsFor = p => PlaneStats.Load(ctx.Zrdr, p),
                AiStatsFor = (p, difficulty) => PlaneStats.LoadForAi(ctx.Zrdr, p, difficulty),
                PaintRng = new RandomNumberGenerator(),
                Zrdr = ctx.Zrdr,
                StockLoadouts = StockLoadouts.Load(),
                WeaponDefs = WeaponDefs.Load(ctx.Zrdr, null),
                Textures = textures,
                Shakes = ShakeDefs.Load(ctx.Zrdr),
            },
            new FlightWorldBindings { Projectiles = pool, Gamez = ctx.Planes }, new HumanRosterBindings());
        var built = new List<FlightController>();
        FlightController Spawn(AiSpawn spawn)
        {
            var plane = roster.SpawnAi(spawn with { PlaneName = ctx.PlaneName, Fit = null, Build = null });
            built.Add(plane);
            return plane;
        }

        try
        {
            var ahead = mission.PlayerStart + Vector3.Forward;
            var captain = Spawn(new AiSpawn(ctx.PlaneName, mission.PlayerStart, ahead, AiPilot.HoldingCourse(mission.PlayerStart, ahead), Team: AimAssist.PlayerTeam));
            var career = new CareerDirector(spec.World, new ProbeSpec(), contract, mission with { WingmanSeats = wingmen },
                SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>()));
            var guest = guestSeat == null ? null : Spawn(new AiSpawn(ctx.PlaneName, mission.PlayerStart, ahead, AiPilot.HoldingCourse(mission.PlayerStart, ahead), Team: AimAssist.PlayerTeam));
            career.SeatAircraft = seat => seat == 0 ? captain : seat == guestSeat ? guest : null;
            career.BuildActors(new InstantActionDirector.ActorBuildInputs
            {
                Rigs = new List<PlayerRig> { new() { Controller = captain } },
                Zrdr = ctx.Zrdr,
                LiveryResolver = livery,
                NetTrailers = new NetTrailerTargets(null, null),
                Spawn = Spawn,
                RegisterVoice = (_, _) => { },
            });
            career.Begin();
            flown(career, captain);
        }
        finally
        {
            foreach (var plane in built)
            {
                plane.Free();
            }

            pool.Free();
        }
    }
}
