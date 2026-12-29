using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The family order, enforced over compiled metadata and the source. Every <c>CSVM.*</c> namespace
/// belongs to one ranked family, and the namespaces of a family stand in an order of their own. A
/// type may name only types in its own namespace or a lower one. The two tables below are the only
/// copy of the order; <c>docs/architecture.md</c> points here. The pairs that break it, all inside a
/// family, are in <see cref="FamilyOrderExceptions"/>. The source is read because the compiler
/// inlines a <c>const</c> (<see cref="SourceReferenceScan"/>).
/// </summary>
[Trait("Tier", "Quick")]
public sealed class FamilyOrderTests
{
    // Lowest first; the longest matching prefix wins, which is how UI.Boards ranks below Flight
    // while the rest of UI ranks above Session.
    private static readonly (string Prefix, int Rank)[] Families =
    {
        ("CSVM.Utils", 1),
        ("CSVM.Extraction", 2),
        ("CSVM.Mech3", 3),
        ("CSVM.Video", 4),
        ("CSVM.Bindings", 5),
        ("CSVM.Sticks", 6),
        ("CSVM.Effects", 7),
        ("CSVM.Net", 8),
        ("CSVM.Display", 9),
        ("CSVM.UI.Boards", 9),
        ("CSVM.Flight", 10),
        ("CSVM.Spec", 11),
        ("CSVM.Session", 12),
        ("CSVM.Tooling", 13),
        ("CSVM.UI", 14),
        ("CSVM.Launch", 15),
        ("CSVM.Testing", 16),
    };

    // Lowest first, for each family of more than one namespace. A name here is exact, no prefix.
    private static readonly string[][] Inside =
    {
        new[] { "CSVM.Mech3", "CSVM.Mech3.Anim" },
        new[]
        {
            "CSVM.Flight.Weapons", "CSVM.Flight.Modes", "CSVM.Flight.Airframe", "CSVM.Flight.Camera",
            "CSVM.Flight.Audio", "CSVM.Flight.Ai", "CSVM.Flight.Hud", "CSVM.Flight.Hangar",
        },
        new[]
        {
            "CSVM.Session.Objectives", "CSVM.Session.Roster", "CSVM.Session.World",
            "CSVM.Session.Campaign", "CSVM.Session.InstantAction", "CSVM.Session.Career",
        },
        new[]
        {
            "CSVM.UI.Menu", "CSVM.UI.Hangar", "CSVM.UI.Campaign", "CSVM.UI.Paint",
            "CSVM.UI.Screens", "CSVM.UI.Menu.Original", "CSVM.UI.Overlays", "CSVM.UI.Labs",
        },
    };

    // A documented dispatch, not a debt: the probe runner hands a scripted run to the harness. The players' build
    // compiles that one place out with the whole of Testing (CSVM.csproj), so a second type here breaks the release.
    private static readonly (string From, string To)[] Exceptions =
    {
        ("CSVM.Tooling.ProbeRunner", "CSVM.Testing"),
    };

    private static readonly Lazy<IReadOnlyList<(string Path, string Text)>> Source =
        new(() => SourceReferenceScan.Read(Path.Combine(TestData.RepoRoot, "CSVM", "src")));

    private static readonly Lazy<List<(string From, string To)>> AllPairs = new(Pairs);

    [Fact]
    public void NoFamilyNamesAFamilyAboveIt()
    {
        var upward = AllPairs.Value
            .Where(p => Rank(Namespace(p.To)) > Rank(Namespace(p.From)))
            .Where(p => !Exceptions.Any(e => Under(p.From, e.From) && Under(Namespace(p.To), e.To)))
            .Select(p => $"{p.From} -> {p.To}")
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        Assert.True(upward.Count == 0, "Upward references between families:" + Lines(upward));
    }

    [Fact]
    public void NoNamespaceNamesOneAboveItInItsFamily()
    {
        var upward = AllPairs.Value
            .Where(p => Above(Namespace(p.From), Namespace(p.To)))
            .Select(p => $"{p.From} -> {p.To}")
            .ToHashSet(StringComparer.Ordinal);

        var allowed = FamilyOrderExceptions.Pairs;
        var added = upward.Except(allowed).OrderBy(p => p, StringComparer.Ordinal).ToList();
        var stale = allowed.Where(p => !upward.Contains(p)).ToList();

        Assert.True(added.Count == 0, "New upward references inside a family:" + Lines(added));
        Assert.True(stale.Count == 0, "FamilyOrderExceptions entries the code no longer produces, take them out:" + Lines(stale));
        Assert.Equal(allowed.OrderBy(p => p, StringComparer.Ordinal), allowed);
    }

    /// <summary>A constant read bare through a <c>using static</c> is in neither the metadata nor the
    /// source scan, so the directive itself may not point upward.</summary>
    [Fact]
    public void NoUsingStaticPointsUpward()
    {
        var statics = SourceReferenceScan.StaticUsings(Source.Value);
        var upward = statics
            .Where(u => Rank(Namespace(u.Type)) > Rank(u.Namespace) || Above(u.Namespace, Namespace(u.Type)))
            .Select(u => $"{u.Place} using static {u.Type}")
            .ToList();

        Assert.NotEmpty(statics);
        Assert.True(upward.Count == 0, "Upward using static:" + Lines(upward));
    }

    [Fact]
    public void EveryNamespaceHasAPlace()
    {
        var namespaces = AssemblyDependencyScan.Namespaces(AssemblyPath())
            .Where(n => n == "CSVM" || n.StartsWith("CSVM.", StringComparison.Ordinal))
            .ToList();

        var unranked = namespaces.Where(n => Rank(n) < 0).ToList();
        var unused = Families.Where(f => !namespaces.Any(n => Under(n, f.Prefix))).Select(f => f.Prefix).ToList();

        Assert.True(unranked.Count == 0, "Namespaces with no row in the family table:" + Lines(unranked));
        Assert.True(unused.Count == 0, "Family rows that match no namespace:" + Lines(unused));

        var shared = namespaces.GroupBy(Family).Where(f => f.Count() > 1).SelectMany(f => f);
        Assert.Equal(shared.OrderBy(n => n, StringComparer.Ordinal), Inside.SelectMany(n => n).OrderBy(n => n, StringComparer.Ordinal));
        Assert.All(Inside, order => Assert.Single(order.Select(Family).Distinct()));
    }

    /// <summary>Narrower than the order, which would let the camera name the weapons and the modes.</summary>
    [Fact]
    public void FlightCameraNamesOnlyAirframeInFlight()
    {
        var broken = AllPairs.Value
            .Where(p => Namespace(p.From) == "CSVM.Flight.Camera" && Family(Namespace(p.To)) == "CSVM.Flight" && Namespace(p.To) != "CSVM.Flight.Airframe")
            .Select(p => $"{p.From} -> {p.To}")
            .ToList();

        Assert.True(broken.Count == 0, "Flight.Camera names more than Flight.Airframe in Flight:" + Lines(broken));
    }

    private static string AssemblyPath() => Path.Combine(AppContext.BaseDirectory, "CSVM.dll");

    // Every CSVM type pair across two namespaces, out of the metadata and the source. A nested type
    // carries its owner's name before a slash, compiler-generated or not, so both ends fold to the owner.
    private static List<(string From, string To)> Pairs() =>
        AssemblyDependencyScan.Violations(
                AssemblyPath(),
                ns => ns == "CSVM" || ns.StartsWith("CSVM.", StringComparison.Ordinal),
                name => name.StartsWith("CSVM.", StringComparison.Ordinal))
            .Select(v => v.Split(" -> ", 2, StringSplitOptions.None))
            .Select(v => (From: Owner(v[0]), To: Owner(v[1])))
            .Concat(SourceReferenceScan.References(Source.Value).Select(r => (r.From, r.To)))
            .Where(p => Namespace(p.From) != Namespace(p.To))
            .Distinct()
            .ToList();

    // The source writes a generic type without the arity its metadata name ends in.
    private static string Owner(string type)
    {
        int end = type.IndexOfAny(new[] { '/', '`' });
        return end < 0 ? type : type[..end];
    }

    private static string Namespace(string type)
    {
        int dot = type.LastIndexOf('.');
        return dot < 0 ? string.Empty : type[..dot];
    }

    private static string Family(string ns) =>
        Families.Select(f => f.Prefix).Where(p => Under(ns, p)).OrderByDescending(p => p.Length).FirstOrDefault(string.Empty);

    private static int Rank(string ns) =>
        Families.Where(f => f.Prefix == Family(ns)).Select(f => f.Rank).DefaultIfEmpty(-1).First();

    // Whether to stands above from in one family's own order.
    private static bool Above(string from, string to) =>
        Inside.FirstOrDefault(order => order.Contains(from)) is { } order && Array.IndexOf(order, to) > Array.IndexOf(order, from);

    private static bool Under(string ns, string prefix) =>
        ns == prefix || ns.StartsWith(prefix + ".", StringComparison.Ordinal);

    private static string Lines(IEnumerable<string> items) =>
        string.Concat(items.Select(i => Environment.NewLine + "    \"" + i + "\","));
}
