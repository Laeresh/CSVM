using System;
using CSVM.Session.Career;
using CSVM.Spec;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>A career sortie's launch and its briefing, engine-free. <c>--career-seed=</c> flies the
/// first offer of a board seeded with its value, on Hawaii's Instant Action folder. One seed is
/// always one contract. A menu sortie keeps its contract's generator inputs through the spec. The
/// briefing reads a spec's job, bearing, waves, targets and objectives.</summary>
public class CareerSortieTests
{
    [Fact]
    public void CareerSeed_FliesTheBoardsFirstOfferOnHawaii()
    {
        var spec = SessionSpec.Parse(new[] { "--career-seed=7" });
        Assert.Equal(7UL, spec.CareerSeed);
        Assert.True(spec.Career);
        Assert.Equal(SessionMode.Fly, spec.Mode);

        var resolved = CareerDirector.ResolveSpec(spec);
        Assert.Equal((CareerDirector.Chapter, "IA1"), (resolved.Chapter, resolved.Mission));
        var (contract, wingmen) = CareerDirector.ContractFor(spec)!.Value;
        Assert.Equal(ContractBoard.FirstOffer(7), contract);
        Assert.Equal(CareerDirector.SeedWingmen, wingmen);
    }

    [Fact]
    public void OneSeed_IsOneContract()
    {
        Assert.Equal(ContractBoard.FirstOffer(7), ContractBoard.FirstOffer(7));
        Assert.NotEqual(ContractBoard.FirstOffer(7).Seed, ContractBoard.FirstOffer(8).Seed);
    }

    [Fact]
    public void ACareerSeedThatIsNoNumber_IsIgnored()
    {
        var spec = SessionSpec.Parse(new[] { "--career-seed=abc" });
        Assert.False(spec.Career);
        Assert.Null(CareerDirector.ContractFor(spec));
        Assert.Equal(spec, CareerDirector.ResolveSpec(spec));
    }

    [Fact]
    public void AMenuSortie_CarriesItsContractsGeneratorInputs()
    {
        var contract = new Contract(4, JobType.Strike, EmployerKind.Militia, 3, 5000, 2, 6, 99);
        var spec = SessionSpec.FromCareer(SessionSpec.Parse(new[] { "--ia=x.json" }), CareerDirector.Chapter,
            CareerDirector.SortieOf(contract, 2), new[] { "player_bhawk" });

        var (back, wingmen) = CareerDirector.ContractFor(spec)!.Value;
        Assert.Equal((contract.Job, contract.Threat, contract.Seed, 2), (back.Job, back.Threat, back.Seed, wingmen));
        Assert.Equal((CareerDirector.Chapter, "IA1", SessionMode.Fly), (spec.Chapter, spec.Mission, spec.Mode));
        Assert.Null(spec.IaPath);
    }

    [Fact]
    public void OtherMenuLaunches_DropACommandLineCareerSeed()
    {
        var cli = SessionSpec.Parse(new[] { "--career-seed=7" });
        Assert.False(SessionSpec.FromMenu(cli, "C1", new[] { "player_bhawk" }, MenuMode.Free).Career);
        Assert.False(SessionSpec.FromCampaign(cli, "pilot", 0, new[] { "player_bhawk" }, 1).Career);
    }

    [Fact]
    public void Briefing_OfAStrike()
    {
        var spec = Spec(JobType.Strike, centre: new Vector3(0f, 0f, -3000f), ReserveTrigger.FirstTargetDestroyed,
            new[] { new MissionObjective(ObjectiveKind.DestroyTargets, true), new MissionObjective(ObjectiveKind.DestroyWave, false) },
            Enemy(EnemyWave.Initial), Enemy(EnemyWave.Initial), Enemy(EnemyWave.Reserve));

        Assert.Equal(
            new[]
            {
                "Strike contract, threat 3 of 5.",
                "The area lies 3.0 km north of your start, bearing 000.",
                "2 enemy aircraft defending the targets.",
                "A reserve of 1 aircraft comes in once the first target is destroyed.",
                "Targets: 2 supply dumps, guarded by 1 flak battery.",
                "Primary: destroy every ground target.",
                "Secondary: shoot down the enemy fighters.",
            },
            CareerBriefing.Lines(spec));
    }

    [Fact]
    public void Briefing_OfAPatrol()
    {
        var spec = Spec(JobType.Patrol, centre: new Vector3(-1000f, 0f, 1000f), ReserveTrigger.TimeElapsed,
            new[] { new MissionObjective(ObjectiveKind.DestroyWave, true), new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve) },
            Enemy(EnemyWave.Initial), Enemy(EnemyWave.Reserve), Enemy(EnemyWave.Reserve));

        Assert.Equal(
            new[]
            {
                "Patrol contract, threat 3 of 5.",
                "The area lies 1.4 km southwest of your start, bearing 225.",
                "1 enemy aircraft on the patrol route.",
                "A reserve of 2 aircraft comes in 120 seconds after the start.",
                "Primary: shoot down the enemy fighters.",
                "Secondary: shoot down the reserve fighters.",
            },
            CareerBriefing.Lines(spec));
    }

    private static EnemyFlight Enemy(EnemyWave wave) => new(0, SkillTier.Regular, Vector3.Zero, 0f, null, wave, 1000);

    private static MissionSpec Spec(JobType job, Vector3 centre, ReserveTrigger trigger, MissionObjective[] objectives, params EnemyFlight[] enemies) => new()
    {
        Job = job,
        Threat = 3,
        Seed = 1,
        Centre = centre,
        PlayerStart = new Vector3(0f, 300f, 0f),
        PlayerHeadingDeg = 0f,
        WingmanSeats = 1,
        Enemies = enemies,
        Targets = job == JobType.Patrol ? Array.Empty<TargetPlacement>() : new[]
        {
            new TargetPlacement("supply_dump", 0f, -3000f, 0),
            new TargetPlacement("supply_dump", 50f, -3000f, 0),
            new TargetPlacement(MissionGenerator.FlakPrefab, 200f, -3000f, 5000),
        },
        Objectives = objectives,
        ReserveTrigger = trigger,
        ReserveDelaySeconds = 120,
        Budget = 30000,
        Spent = 8000,
    };
}
