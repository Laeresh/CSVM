using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.Session.World;
using Xunit;

namespace CSVM.Tests;

/// <summary>Which routes, classes and colours a world's neutral traffic takes by seed, over the shipped classes and factions.</summary>
public class TrafficTests
{
    private const string Home = "Empire State";

    private static readonly string[] Civil = { "Cargo", "Passenger", "Luxury Passenger" };

    private static IReadOnlyDictionary<string, ZeppelinClass> Classes => ZeppelinCatalogue.Shipped.Classes;

    private static IReadOnlyList<Faction> Factions => Session.Career.Factions.Shipped.All;

    [Fact]
    public void OneOrTwoHullsOnDistinctOfferedRoutes()
    {
        Assert.Empty(Traffic.Choose(1, 0, Home, Classes.Values, Factions));
        var counts = Enumerable.Range(0, 200).Select(seed => Traffic.Choose((ulong)seed, 5, Home, Classes.Values, Factions)).ToList();
        Assert.All(counts, p => Assert.InRange(p.Count, 1, Traffic.MaxHulls));
        Assert.All(counts, p => Assert.Equal(p.Count, p.Select(x => x.Route).Distinct().Count()));
        Assert.All(counts.SelectMany(p => p), p => Assert.InRange(p.Route, 0, 4));
        Assert.Contains(counts, p => p.Count == 1);
        Assert.Contains(counts, p => p.Count == 2);
        Assert.All(Enumerable.Range(0, 50).Select(seed => Traffic.Choose((ulong)seed, 1, Home, Classes.Values, Factions)), p => Assert.Single(p));
    }

    [Fact]
    public void ASeedGivesOneTrafficWhateverTheInputOrder()
    {
        Assert.Equal(Traffic.Choose(77, 4, Home, Classes.Values, Factions), Traffic.Choose(77, 4, Home, Classes.Values.Reverse(), Factions.Reverse()));
    }

    [Fact]
    public void MostWearThePortsNationAndTheRestAnotherNationOrACorporation()
    {
        var picks = Picks(Home).ToList();
        double home = picks.Count(p => p.Owner == Home) / (double)picks.Count;
        Assert.InRange(home, 0.65, 0.85);
        var kinds = picks.Where(p => p.Owner != Home).Select(p => Session.Career.Factions.Shipped.Of(p.Owner)!.Kind).Distinct().ToList();
        Assert.Equal(new[] { FactionKind.Corporation, FactionKind.Nation }, kinds.Order());
    }

    [Fact]
    public void AHomeHullFliesItsNationsClassWhereTheRoleHasOne()
    {
        // Cleveland, Imperial, Liberty and Lorain are the Empire State's civil classes, so every civil hull in its colours is one of them.
        var home = Picks(Home).Where(p => p.Owner == Home && Civil.Contains(Classes[p.Class].Role)).ToList();
        Assert.Equal(new[] { "cleveland", "imperial", "liberty", "lorain" }, home.Select(p => p.Class).Distinct().Order());

        // Hawaii's navy owns no class, so its hulls draw from every civil class.
        Assert.Equal(new[] { "cargo_hull", "chicago", "cleveland", "hercules", "imperial", "liberty", "lorain", "stratoliner" },
            Picks("Kingdom of Hawaii").Where(p => Civil.Contains(Classes[p.Class].Role)).Select(p => p.Class).Distinct().Order());
    }

    [Fact]
    public void MostAreCivilAndSomeAreWarships()
    {
        var picks = Picks(null).ToList();
        double civil = picks.Count(p => Civil.Contains(Classes[p.Class].Role)) / (double)picks.Count;
        Assert.InRange(civil, 0.65, 0.85);
        Assert.Equal(new[] { "altsoba", "cargo_hull", "chicago", "cleveland", "echo", "hercules", "imperial", "kyritz", "legacy", "liberty", "lorain", "machiavellie", "paladin", "ridgerunner", "river", "san_jacinto", "scimitar", "sealth", "sentinel", "stonewall", "stratoliner", "zephir", "zodiac" }, picks.Select(p => p.Class).Distinct().Order());
    }

    [Fact]
    public void WithoutAPortAHullWearsItsClassNationWhereThatIsAFaction()
    {
        var picks = Picks(null).ToList();

        // Chicago's and the cargo zeppelin's nations are no faction, so they always wear another's colours.
        Assert.DoesNotContain(picks, p => p.Owner == Classes[p.Class].Nation && Session.Career.Factions.Shipped.Of(p.Owner) == null);
        var imperial = picks.Where(p => p.Class == "imperial").ToList();
        Assert.InRange(imperial.Count(p => p.Owner == Home) / (double)imperial.Count, 0.65, 0.85);
    }

    private static IEnumerable<Traffic.Pick> Picks(string? home, int routes = 5) =>
        Enumerable.Range(0, 400).SelectMany(seed => Traffic.Choose((ulong)seed, routes, home, Classes.Values, Factions));
}
