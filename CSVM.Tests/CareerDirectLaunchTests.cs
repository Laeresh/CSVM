using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Xunit;

namespace CSVM.Tests;

/// <summary><c>--career-contract-seed=</c>: a career job launched straight from the command line, with its hulls and wingmen.</summary>
public class CareerDirectLaunchTests
{
    /// <summary>The flags give career-cargo-raid's C2 raids on the cargo hull, the stern crane's on seed 23 and the deck's on 57.
    /// The suite builds them with <see cref="CareerSorties.DirectContract"/>.</summary>
    [Theory]
    [InlineData(23UL)]
    [InlineData(57UL)]
    public void TheFlagsGiveTheCargoRaidSuitesContract(ulong seed)
    {
        var spec = Launch($"--career-contract-seed={seed}", "--career-job=cargo-raid", "--chapter=C2");
        var suite = new Contract(0, JobType.CargoRaid, EmployerKind.Broker, 3, 0, 0, 0, seed, "C2");
        Assert.Equal(suite, CareerSorties.DirectContract(JobType.CargoRaid, seed, "C2"));
        Assert.Equal("C2", spec.World.Chapter);
        Assert.Equal(suite, Flown(spec));

        var seated = CareerSorties.SeatFreshGang(spec, () => null);
        Assert.Equal(suite, Flown(seated));
        Assert.Equal(CareerSorties.SeedWingmen, CareerSorties.ContractFor(seated.World)!.Value.Wingmen);
    }

    [Fact]
    public void TheHullsWingmenAndPlaneRideTheSortie()
    {
        var spec = CareerSorties.SeatFreshGang(Launch("--career-contract-seed=23", "--career-job=cargo-raid", "--chapter=C2",
            "--career-enemy-zep=cargo_hull,deck", "--career-own-zep=imperial", "--career-wingmen=3", "--plane=player_fury"), () => null);
        var sortie = spec.World.CareerSortie!.Value;
        Assert.Equal(("cargo_hull", "deck", "imperial"), (sortie.HullClass, sortie.HullFitting, sortie.ZeppelinClass));
        Assert.Equal(4, sortie.Seats!.Count);
        Assert.Equal(3, CareerSorties.ContractFor(spec.World)!.Value.Wingmen);
        Assert.Equal("player_fury", spec.Aircraft.PlaneName);

        // A fitting off the cargo hull and an unknown class are dropped.
        var dropped = CareerSorties.SeatFreshGang(Launch("--career-contract-seed=23", "--career-job=escort", "--chapter=C3",
            "--career-enemy-zep=chicago,stern", "--career-own-zep=nonsense"), () => null).World.CareerSortie!.Value;
        Assert.Equal(("chicago", null, null), (dropped.HullClass, dropped.HullFitting, dropped.ZeppelinClass));
    }

    /// <summary>With no <c>--career-enemy-zep=</c> the contract's own pick flies: the cargo hull, the stern crane on 23 and the deck on 57.</summary>
    [Theory]
    [InlineData(23UL, false)]
    [InlineData(57UL, true)]
    public void TheSeedsPickTheCargoHullsCraneAndDeck(ulong seed, bool deck)
    {
        var spec = CareerSorties.SeatFreshGang(Launch($"--career-contract-seed={seed}", "--career-job=cargo-raid", "--chapter=C2"), () => null);
        var sortie = spec.World.CareerSortie!.Value;
        Assert.Equal(("cargo_hull", null, null), (HullChoice.Choose(Flown(spec), original: false, ZeppelinCatalogue.Shipped.Classes.Values), sortie.HullClass, sortie.HullFitting));
        var shown = CargoHull.Fittings(CargoHull.SeedOf(sortie.HullFitting, seed));
        Assert.Equal(("stern", deck), (shown.Crane, shown.Deck));
    }

    /// <summary>On a career sortie <c>--loadout=</c> fits the launching machine's first player alone; elsewhere every seat.</summary>
    [Fact]
    public void ACareerLoadoutFitsTheCaptainAlone()
    {
        Assert.Equal("pfury", HumanFlightAdapter.LoadoutOverrideFor("pfury", career: true, menuSeat: 0));
        Assert.Null(HumanFlightAdapter.LoadoutOverrideFor("pfury", career: true, menuSeat: 1));
        Assert.Null(HumanFlightAdapter.LoadoutOverrideFor("pfury", career: true, menuSeat: -1));
        Assert.Equal("pfury", HumanFlightAdapter.LoadoutOverrideFor("pfury", career: false, menuSeat: 1));
    }

    /// <summary>A plain <c>--career-seed=</c> with <c>--career-job=</c> takes the job where it always did.
    /// That is where <see cref="CareerSorties.CanFly"/> clears it, off the train jobs, which need a train world.</summary>
    [Fact]
    public void ASeedLaunchesJobRuleIsUnchanged()
    {
        var first = ContractBoard.FirstOffer(5);
        foreach (var job in Enum.GetValues<JobType>())
        {
            bool before = CareerSorties.CanFly(first.Chapter, job) && job is not (JobType.TrainDefence or JobType.TrainAttack);
            Assert.Equal(before ? first with { Job = job } : first, Flown(Launch("--career-seed=5", $"--career-job={Kebab(job)}")));
        }
    }

    [Theory]
    [InlineData("stern")]
    [InlineData("side")]
    [InlineData("trapeze")]
    [InlineData("deck")]
    public void AFittingPicksASeedShowingIt(string fitting)
    {
        foreach (ulong seed in new ulong[] { 0, 23, 57, 1000 })
        {
            var shown = CargoHull.Fittings(CargoHull.SeedOf(fitting, seed));
            Assert.True(fitting == "deck" ? shown.Deck : shown.Crane == fitting);
        }

        Assert.Equal(23UL, CargoHull.SeedOf("stern", 23));
        Assert.Equal(57UL, CargoHull.SeedOf("deck", 57));
        Assert.Equal(23UL, CargoHull.SeedOf(null, 23));

        // A decked hull docks on its crane, so its own seed shows the crane too.
        Assert.Equal(57UL, CargoHull.SeedOf("stern", 57));
    }

    /// <summary>Every job flies on every chapter <see cref="CareerSorties.CannotFly"/> clears, with no board behind it; any
    /// other flies a patrol. Only the train jobs need a train world, and an air race flies as the Stunt Race it launches.</summary>
    [Fact]
    public void EveryJobFliesOnEveryChapterThatCanFlyIt()
    {
        foreach (string chapter in new[] { "C1", "C2", "C3", "C4", "C5" })
        {
            foreach (var job in Enum.GetValues<JobType>())
            {
                var launch = Launch("--career-contract-seed=5", $"--career-job={Kebab(job)}", $"--chapter={chapter}");
                var contract = Flown(launch);
                bool flies = CareerSorties.CannotFly(job, chapter, null) == null;
                Assert.Equal(CareerSorties.DirectContract(flies ? job : JobType.Patrol, 5, chapter), contract);
                Assert.Equal(job == JobType.AirRace, Raced(launch).Kind.Stunt);
            }
        }

        Assert.All(new[] { "C1", "C2", "C3", "C4", "C5" }, c => Assert.Null(CareerSorties.CannotFly(JobType.CargoRaid, c, null)));
        Assert.All(new[] { "C1", "C2", "C3", "C4", "C5" }, c => Assert.Null(CareerSorties.CannotFly(JobType.AirRace, c, null)));
        Assert.NotNull(CareerSorties.CannotFly(JobType.TrainDefence, "C3", null));

        var train = Launch("--career-contract-seed=1", "--career-job=train-defence", "--stage=generated:appalachia,1");
        Assert.Equal(CareerSorties.DirectContract(JobType.TrainDefence, 1, train.World.Chapter, new GeneratedStage("appalachia", 1, false)), Flown(train));
    }

    /// <summary>An air race's flags launch what the career board does for the contract, on every world with a course:
    /// <see cref="CareerSorties.RaceSpec(SessionSpec, Contract, string, LoadoutChoice?, CustomPlaneDef?, CareerTunes, IReadOnlyList{CareerSeatSpec}?)"/>
    /// of the fresh gang's wing. A plain seed's race takes the same path over its first offer's world.</summary>
    [Fact]
    public void AnAirRacesFlagsLaunchTheBoardsStuntRace()
    {
        var gang = CareerSorties.FreshGangSeats(null, CareerSorties.SeedWingmen);
        void AssertTheBoardsRace(SessionSpec launch, Contract contract, (string, string) course)
        {
            Assert.Equal(contract, Flown(launch));
            var race = Raced(launch);
            var rolled = CareerSorties.SortieOf(contract, CareerSorties.SeedWingmen);
            var board = CareerSorties.RaceSpec(launch, contract, StockAirframes.Node(gang[0].Build.Airframe), gang[0].Fit, gang[0].Build, CareerTunes.Default, gang)
                .WithCareerRace(true, rolled.Sky, rolled.Weather);
            Assert.Equal(course, race.Kind.Course);
            Assert.Equal((board.Kind.Course, true, DogfightMissionType.StuntRace), (race.Kind.Course, race.World.CareerRace, race.Match.MissionType));
            Assert.Equal((board.World.RaceSky, board.World.RaceWeather, board.World.GeneratedSeed, board.World.Chapter),
                (race.World.RaceSky, race.World.RaceWeather, race.World.GeneratedSeed, race.World.Chapter));
            Assert.Equal((board.Aircraft.PlaneName, 1, CareerTunes.Default.AirRaceMinutes), (race.Aircraft.PlaneName, race.Aircraft.Players, race.Match.VsTimeMinutes));
            Assert.Equal(board.Match.VsBots, race.Match.VsBots);
            Assert.Equivalent(gang[0].Build, Assert.Single(race.Aircraft.MenuCustomPlanes), strict: true);
            Assert.Equal(Picks(gang[0].Fit), Picks(Assert.Single(race.Aircraft.MenuLoadouts)));
            Assert.True(race is { Kind: { Stunt: true, CourseRefusal: null }, World.Career: false, ScoresThrowaway: true });
        }

        foreach (string chapter in CareerSorties.AllRaceCourses.Select(c => c.Chapter).Distinct())
        {
            foreach (ulong seed in new ulong[] { 5, 23, 57 })
            {
                var contract = CareerSorties.DirectContract(JobType.AirRace, seed, chapter);
                AssertTheBoardsRace(Launch($"--career-contract-seed={seed}", "--career-job=air-race", $"--chapter={chapter}"), contract, (chapter, CareerSorties.RaceCourse(contract)!));
            }
        }

        var first = ContractBoard.FirstOffer(5) with { Job = JobType.AirRace };
        AssertTheBoardsRace(Launch("--career-seed=5", "--career-job=air-race"), first, (first.Chapter, CareerSorties.RaceCourse(first)!));

        using (GeneratedRaceCourses.With(new[] { ("PLAINS-1", "Plains_Oval") }))
        {
            var world = new GeneratedStage("plains", 1, false);
            AssertTheBoardsRace(Launch("--career-contract-seed=5", "--career-job=air-race", "--stage=generated:plains,1"),
                CareerSorties.DirectContract(JobType.AirRace, 5, BiomeProfile.Named("plains")!.Chapter, world), ("PLAINS-1", "Plains_Oval"));
        }
    }

    /// <summary>A world with no course, a chapter's or a generated one, warns and flies the patrol a plain sortie does.</summary>
    [Theory]
    [InlineData("--chapter=C1C")]
    [InlineData("--stage=generated:plains,2")]
    public void AnAirRaceWithNoCourseFliesAPatrol(string world)
    {
        using var courses = GeneratedRaceCourses.With(new[] { ("PLAINS-1", "Plains_Oval") });
        var launch = Launch("--career-contract-seed=5", "--career-job=air-race", world);
        var warned = Warned(() => Assert.Same(launch, Raced(launch)));
        Assert.Contains(warned, l => l.Contains("the world has no race course; flying a patrol", StringComparison.Ordinal));
        Assert.Equal(JobType.Patrol, Flown(launch).Job);
    }

    /// <summary>In a race the plane, the fit, the wingmen and both cheats hold. The hulls, the wingmen's skill and a
    /// <c>--players=</c> above 1, which no race flies, each warn.</summary>
    [Fact]
    public void ARacesOtherFlagsHoldOrWarn()
    {
        var held = Raced(Launch("--career-contract-seed=5", "--career-job=air-race", "--chapter=C3", "--career-wingmen=3", "--plane=player_fury",
            "--loadout=pbloodhawk", "--infinite-ammo", "--no-damage"));
        Assert.Equal(("player_fury", "pbloodhawk", true, true),
            (held.Aircraft.PlaneName, held.Aircraft.LoadoutOverride, held.Aircraft.InfiniteAmmo, held.Aircraft.NoDamage));
        Assert.Null(held.Aircraft.MenuCustomPlanes.Single());
        Assert.Equal(3 + CareerTunes.Default.AirRaceRivals, held.Match.VsBots.Count);
        Assert.All(held.Match.VsBots.Take(3), b => Assert.True(b.Plane != null && b.Callsign.Length > 0));

        var warned = Warned(() => Raced(Launch("--career-contract-seed=5", "--career-job=air-race", "--chapter=C3", "--career-own-zep=imperial",
            "--career-enemy-zep=cargo_hull,deck", "--career-wingman-skill=9", "--players=2")));
        Assert.All(new[] { "--career-own-zep=imperial", "--career-enemy-zep=cargo_hull", "--career-wingman-skill=9", "--players=2" },
            flag => Assert.Contains(warned, l => l.Contains(flag, StringComparison.Ordinal)));
    }

    private static List<string> Warned(Action launch)
    {
        var lines = new List<string>();
        using (Log.PushConsoleSink(lines.Add))
        {
            launch();
        }

        return lines;
    }

    // A fit's pylon and gun picks, which it hands out one by one.
    private static string?[] Picks(LoadoutChoice? fit) => Enumerable.Range(1, LoadoutChoice.MaxPylon).Select(p => fit!.PylonFor(p))
        .Concat(Enumerable.Range(0, LoadoutChoice.MaxGunSlot + 1).Select(s => fit!.GunAmmoFor(s))).ToArray();

    private static SessionSpec Raced(SessionSpec launch) => CareerSorties.SeedRace(launch, () => null);

    private static SessionSpec Launch(params string[] args) => CareerSorties.ResolveSpec(SessionSpec.Parse(args));

    private static Contract Flown(SessionSpec spec) => CareerSorties.ContractFor(spec.World)!.Value.Contract;

    private static string Kebab(JobType job) =>
        string.Concat(job.ToString().Select((c, i) => i > 0 && char.IsUpper(c) ? "-" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
}
