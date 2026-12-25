using System;
using System.Linq;
using CSVM.Mech3;
using CSVM.Session.Career;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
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
        Assert.Equal(CareerSorties.SeedWingmen, CareerSorties.ContractFor(seated)!.Value.Wingmen);
    }

    [Fact]
    public void TheHullsWingmenAndPlaneRideTheSortie()
    {
        var spec = CareerSorties.SeatFreshGang(Launch("--career-contract-seed=23", "--career-job=cargo-raid", "--chapter=C2",
            "--career-enemy-zep=cargo_hull,deck", "--career-own-zep=imperial", "--career-wingmen=3", "--plane=player_fury"), () => null);
        var sortie = spec.World.CareerSortie!.Value;
        Assert.Equal(("cargo_hull", "deck", "imperial"), (sortie.HullClass, sortie.HullFitting, sortie.ZeppelinClass));
        Assert.Equal(4, sortie.Seats!.Count);
        Assert.Equal(3, CareerSorties.ContractFor(spec)!.Value.Wingmen);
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
    /// other flies a patrol. Only the train jobs fly over a train world, and no direct launch flies an air race.</summary>
    [Fact]
    public void EveryJobFliesOnEveryChapterThatCanFlyIt()
    {
        foreach (string chapter in new[] { "C1", "C2", "C3", "C4", "C5" })
        {
            foreach (var job in Enum.GetValues<JobType>())
            {
                var contract = Flown(Launch("--career-contract-seed=5", $"--career-job={Kebab(job)}", $"--chapter={chapter}"));
                bool flies = CareerSorties.CannotFly(job, chapter, null, direct: true) == null;
                Assert.Equal(CareerSorties.DirectContract(flies ? job : JobType.Patrol, 5, chapter), contract);
            }
        }

        Assert.All(new[] { "C1", "C2", "C3", "C4", "C5" }, c => Assert.Null(CareerSorties.CannotFly(JobType.CargoRaid, c, null, direct: true)));
        Assert.NotNull(CareerSorties.CannotFly(JobType.AirRace, "C1", null, direct: true));
        Assert.NotNull(CareerSorties.CannotFly(JobType.TrainDefence, "C3", null, direct: true));

        var train = Launch("--career-contract-seed=1", "--career-job=train-defence", "--stage=generated:appalachia,1");
        Assert.Equal(CareerSorties.DirectContract(JobType.TrainDefence, 1, train.World.Chapter, new GeneratedStage("appalachia", 1, false)), Flown(train));
    }

    private static SessionSpec Launch(params string[] args) => CareerSorties.ResolveSpec(SessionSpec.Parse(args));

    private static Contract Flown(SessionSpec spec) => CareerSorties.ContractFor(spec)!.Value.Contract;

    private static string Kebab(JobType job) =>
        string.Concat(job.ToString().Select((c, i) => i > 0 && char.IsUpper(c) ? "-" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
}
