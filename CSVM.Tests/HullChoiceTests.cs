using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.Session.World;
using Xunit;

namespace CSVM.Tests;

/// <summary>Which class a career job's zeppelin slot flies, over the shipped classes, bound for the assembly since
/// <c>res://</c> needs the engine.</summary>
public class HullChoiceTests
{
    // How Picks names the world's own hull.
    private const string Original = "(original)";

    private static IReadOnlyDictionary<string, ZeppelinClass> Shipped => ZeppelinCatalogue.Shipped.Classes;

    [Fact]
    public void AnAssaultsThreatBandsNameTheWarshipRoles()
    {
        Assert.Equal(new[] { "Patrol", "Frigate", "Destroyer", "Battleship", "Battleship" },
            Enumerable.Range(1, 5).Select(t => HullChoice.RolesOf(JobType.ZeppelinAssault, t).Single()));
        Assert.Equal(new[] { "Cargo" }, HullChoice.RolesOf(JobType.CargoRaid, 3));
        Assert.Equal(new[] { "Cargo", "Passenger" }, HullChoice.RolesOf(JobType.Escort, 3));
        Assert.Equal(new[] { "Cargo", "Passenger" }, HullChoice.RolesOf(JobType.ClientDefence, 3));
        Assert.Empty(HullChoice.RolesOf(JobType.Patrol, 3));
    }

    [Fact]
    public void AFixedSeedAndOwnerGiveAFixedClass()
    {
        var escort = Contract(JobType.Escort, 3, 12345, employer: "black-hat");
        Assert.Equal("cargo_hull", HullChoice.Choose(escort, original: true, Shipped.Values));
        Assert.Equal(HullChoice.Choose(escort, true, Shipped.Values), HullChoice.Choose(escort, true, Shipped.Values.Reverse()));
    }

    /// <summary>The engine suites that check one class's parts fly it on these seeds. A new class moves the picks, so a
    /// failure here asks for a new seed in CareerSuites and NetCoopCareerSuites.</summary>
    [Theory]
    [InlineData(9UL, JobType.Escort, "chicago")]
    [InlineData(1086UL, JobType.ClientDefence, "imperial")]
    [InlineData(2963UL, JobType.ClientDefence, "chicago")]
    [InlineData(32UL, JobType.ZeppelinAssault, "kyritz")]
    public void TheSuitesSeedsPickTheirClasses(ulong seed, JobType job, string wanted)
    {
        var offer = ContractBoard.FirstOffer(seed);
        Assert.Equal((job, wanted), (offer.Job, HullChoice.Choose(offer, original: true, Shipped.Values)));
    }

    /// <summary>The zeppelin lab builds each fitting on the seed a raid boards it on, and that seed wears it.</summary>
    [Theory]
    [InlineData("side", 42UL)]
    [InlineData("stern", 23UL)]
    [InlineData("trapeze", 49UL)]
    [InlineData("deck", 57UL)]
    public void TheLabBuildsEachFittingOnItsRaidSeed(string fitting, ulong seed)
    {
        Assert.Equal(seed, CargoHull.SeedOf(fitting));
        var fits = CargoHull.Fittings(seed);
        Assert.True(fitting == "deck" ? fits.Deck : fits.Crane == fitting && !fits.Deck);
    }

    /// <summary>The same for the contracts CareerSuites builds on a world of its choice, C2's raids and the borrowed hulls.</summary>
    [Theory]
    [InlineData(23UL, "cargo_hull", "stern", false)]
    [InlineData(42UL, "cargo_hull", "side", false)]
    [InlineData(49UL, "cargo_hull", "trapeze", false)]
    [InlineData(57UL, "cargo_hull", "stern", true)]
    [InlineData(47UL, "hercules", null, false)]
    public void TheRaidSeedsFlyTheirCranes(ulong seed, string wanted, string? crane, bool deck)
    {
        Assert.Equal(wanted, HullChoice.Choose(Contract(JobType.CargoRaid, 3, seed), original: false, Shipped.Values));
        Assert.Equal(crane ?? CargoHull.Fittings(seed).Crane, CargoHull.Fittings(seed).Crane);
        Assert.Equal(deck, crane != null && CargoHull.Fittings(seed).Deck);
        Assert.All(new[] { JobType.ClientDefence, JobType.Escort }, job => Assert.Null(HullChoice.Choose(Contract(job, 3, 4), original: true, Shipped.Values)));
    }

    [Fact]
    public void EveryCandidateFliesOnSomeSeed()
    {
        Assert.Equal(new[] { Original, "cargo_hull", "chicago", "cleveland", "hercules", "imperial", "liberty", "lorain", "stratoliner" }, Picks(Contract(JobType.Escort, 3, 0), true).Order(System.StringComparer.Ordinal));
        Assert.Equal(new[] { "cargo_hull", "chicago", "cleveland", "hercules", "liberty", "lorain" }, Picks(Contract(JobType.CargoRaid, 3, 0), false).Order(System.StringComparer.Ordinal));
        Assert.Equal(new[] { Original, "altsoba", "echo", "ridgerunner", "scimitar", "sentinel" }, Picks(Contract(JobType.ZeppelinAssault, 1, 0), true).Order(System.StringComparer.Ordinal));
    }

    [Fact]
    public void TheOwnersNationIsPreferred()
    {
        // Two battleships of two nations: each nation's target flies only its own or the world's hull, anyone else's either.
        Assert.Equal(new[] { Original, "stonewall" }, Picks(Contract(JobType.ZeppelinAssault, 5, 0, target: "Confederation of Dixie"), true).Order(System.StringComparer.Ordinal));
        Assert.Equal(new[] { Original, "legacy" }, Picks(Contract(JobType.ZeppelinAssault, 5, 0, target: "Republic of Texas"), true).Order(System.StringComparer.Ordinal));
        Assert.Equal(new[] { Original, "legacy", "machiavellie", "stonewall", "zephir" }, Picks(Contract(JobType.ZeppelinAssault, 5, 0, target: "black-hat"), true).Order(System.StringComparer.Ordinal));

        // Three frigates, the same way: Pacifica's Sealth, Texas's San Jacinto and Hughes Aviation's Zodiac.
        Assert.Equal(new[] { "sealth" }, Picks(Contract(JobType.ZeppelinAssault, 2, 0, target: "Pacifica"), false));
        Assert.Equal(new[] { "san_jacinto", "sealth", "zodiac" }, Picks(Contract(JobType.ZeppelinAssault, 2, 0, target: "black-hat"), false).Order(System.StringComparer.Ordinal));

        // The Empire State's cargo is its own Cleveland, Liberty or Lorain, and an escort it hires flies one of them or its Imperial.
        Assert.Equal(new[] { "cleveland", "liberty", "lorain" }, Picks(Contract(JobType.CargoRaid, 3, 0, target: "Empire State"), false).Order(System.StringComparer.Ordinal));
        Assert.Equal(new[] { "cleveland", "imperial", "liberty", "lorain" }, Picks(Contract(JobType.Escort, 3, 0, employer: "Empire State"), false).Order(System.StringComparer.Ordinal));
    }

    [Fact]
    public void ARoleWithNoClassFallsToTheNearestHeavierFirst()
    {
        // Every rung has a class of its own: the frigates San Jacinto, Sealth and Zodiac, the destroyer Kyritz.
        Assert.Equal(new[] { "san_jacinto", "sealth", "zodiac" }, Picks(Contract(JobType.ZeppelinAssault, 2, 0), false).Order(System.StringComparer.Ordinal));
        Assert.Equal(new[] { "kyritz" }, Picks(Contract(JobType.ZeppelinAssault, 3, 0), false));

        // Without the middle rungs a frigate falls to the Patrols beside it, since no Destroyer exists.
        var ladder = Shipped.Values.Where(c => c.Role is not ("Frigate" or "Destroyer")).ToList();
        Assert.Equal(new[] { "altsoba", "echo", "ridgerunner", "scimitar", "sentinel" }, Picks(Contract(JobType.ZeppelinAssault, 2, 0), false, ladder).Order(System.StringComparer.Ordinal));

        // A destroyer has a Frigate and a Battleship beside it, and takes the heavier.
        var classes = ladder.Append(Shipped["echo"] with { Name = "corvette", Role = "Frigate" }).ToList();
        Assert.Equal(new[] { "legacy", "machiavellie", "stonewall", "zephir" }, Picks(Contract(JobType.ZeppelinAssault, 3, 0), false, classes).Order(System.StringComparer.Ordinal));

        // With no class at all the slot keeps what it borrows.
        Assert.Null(HullChoice.Choose(Contract(JobType.ZeppelinAssault, 3, 7), false, Enumerable.Empty<ZeppelinClass>()));
    }

    [Fact]
    public void ACargoRaidKeepsItsWorldsOwnTransport() =>
        Assert.Equal(new string?[] { Original }, Picks(Contract(JobType.CargoRaid, 3, 0), true));

    /// <summary>Binds <see cref="ZeppelinCatalogue.Shipped"/> to the repository's folder before any test runs.</summary>
    [ModuleInitializer]
    internal static void BindShipped() =>
        ZeppelinCatalogue.Shipped = ZeppelinCatalogue.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "zeppelins"));

    // Every pick over 400 seeds of contract's job, threat and owners.
    private static List<string> Picks(Contract contract, bool original, IEnumerable<ZeppelinClass>? classes = null) =>
        Enumerable.Range(0, 400).Select(s => HullChoice.Choose(contract with { Seed = (ulong)s }, original, classes ?? Shipped.Values) ?? Original).Distinct().ToList();

    private static Contract Contract(JobType job, int threat, ulong seed, string? employer = null, string? target = null) =>
        new(0, job, EmployerKind.Broker, threat, 0, 0, 0, seed, "C2", EmployerFaction: employer, TargetFaction: target);
}
