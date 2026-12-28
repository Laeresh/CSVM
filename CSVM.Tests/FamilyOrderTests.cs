using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The family order, enforced over compiled metadata and the source. Every <c>CSVM.*</c> namespace
/// belongs to one ranked family, and a type may name only types in its own family or a lower one.
/// The rank table below is the only copy of the order; <c>docs/architecture.md</c> points here. Each
/// reference that breaks the order today is an exact type pair in <see cref="Allowed"/>. That list
/// only shrinks: a new pair fails, and so does an entry the code no longer produces. The source is
/// read because the compiler inlines a <c>const</c> (<see cref="SourceReferenceScan"/>).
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

    // A documented dispatch, not a debt: the probe runner hands a scripted run to the harness.
    private static readonly (string From, string To)[] Exceptions =
    {
        ("CSVM.Tooling", "CSVM.Testing"),
    };

    private static readonly string[] Allowed = Array.Empty<string>();

    private static readonly Lazy<IReadOnlyList<(string Path, string Text)>> Source =
        new(() => SourceReferenceScan.Read(Path.Combine(TestData.RepoRoot, "CSVM", "src")));

    private static readonly Lazy<List<(string From, string To)>> AllPairs = new(Pairs);

    [Fact]
    public void NoFamilyNamesAFamilyAboveIt()
    {
        var upward = AllPairs.Value
            .Where(p => Rank(Namespace(p.To)) > Rank(Namespace(p.From)))
            .Where(p => !Exceptions.Any(e => Under(Namespace(p.From), e.From) && Under(Namespace(p.To), e.To)))
            .Select(p => $"{p.From} -> {p.To}")
            .ToHashSet(StringComparer.Ordinal);

        var added = upward.Where(p => Array.IndexOf(Allowed, p) < 0).OrderBy(p => p, StringComparer.Ordinal).ToList();
        var stale = Allowed.Where(p => !upward.Contains(p)).ToList();

        Assert.True(added.Count == 0, "New upward references:" + Lines(added));
        Assert.True(stale.Count == 0, "Allowlist entries the code no longer produces:" + Lines(stale));
        Assert.Equal(Allowed.OrderBy(p => p, StringComparer.Ordinal), Allowed);
    }

    /// <summary>A constant read bare through a <c>using static</c> is in neither the metadata nor the
    /// source scan, so the directive itself may not point upward.</summary>
    [Fact]
    public void NoUsingStaticNamesAFamilyAboveIt()
    {
        var statics = SourceReferenceScan.StaticUsings(Source.Value);
        var upward = statics
            .Where(u => Rank(Namespace(u.Type)) > Rank(u.Namespace))
            .Select(u => $"{u.Place} using static {u.Type}")
            .ToList();

        Assert.NotEmpty(statics);
        Assert.True(upward.Count == 0, "Upward using static:" + Lines(upward));
    }

    [Fact]
    public void EveryNamespaceHasARank()
    {
        var namespaces = AssemblyDependencyScan.Namespaces(AssemblyPath())
            .Where(n => n == "CSVM" || n.StartsWith("CSVM.", StringComparison.Ordinal))
            .ToList();

        var unranked = namespaces.Where(n => Rank(n) < 0).ToList();
        var unused = Families.Where(f => !namespaces.Any(n => Under(n, f.Prefix))).Select(f => f.Prefix).ToList();

        Assert.True(unranked.Count == 0, "Namespaces with no row in the family table:" + Lines(unranked));
        Assert.True(unused.Count == 0, "Family rows that match no namespace:" + Lines(unused));
    }

    [Fact]
    public void WithinFamilyRulesHold()
    {
        var rules = new (string Rule, Func<string, bool> From, Func<string, bool> To)[]
        {
            ("Flight.Camera names only Flight.Airframe in Flight",
                n => Under(n, "CSVM.Flight.Camera"),
                n => Under(n, "CSVM.Flight") && !Under(n, "CSVM.Flight.Camera") && !Under(n, "CSVM.Flight.Airframe")),
            ("nothing else in Flight names Flight.Hangar",
                n => Under(n, "CSVM.Flight") && !Under(n, "CSVM.Flight.Hangar"),
                n => Under(n, "CSVM.Flight.Hangar")),
            ("nothing else in UI names UI.Labs",
                n => Under(n, "CSVM.UI") && !Under(n, "CSVM.UI.Labs"),
                n => Under(n, "CSVM.UI.Labs")),
            ("UI.Hangar names only UI.Boards and the shared UI.Menu in UI",
                n => Under(n, "CSVM.UI.Hangar"),
                n => Under(n, "CSVM.UI") && !Under(n, "CSVM.UI.Hangar") && !Under(n, "CSVM.UI.Boards") && n != "CSVM.UI.Menu"),
        };

        var pairs = AllPairs.Value;
        var broken = rules
            .SelectMany(r => pairs
                .Where(p => r.From(Namespace(p.From)) && r.To(Namespace(p.To)))
                .Select(p => $"{r.Rule}: {p.From} -> {p.To}"))
            .ToList();

        Assert.True(broken.Count == 0, "Within-family rules broken:" + Lines(broken));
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

    private static int Rank(string ns) =>
        Families.Where(f => Under(ns, f.Prefix)).OrderByDescending(f => f.Prefix.Length).Select(f => f.Rank).DefaultIfEmpty(-1).First();

    private static bool Under(string ns, string prefix) =>
        ns == prefix || ns.StartsWith(prefix + ".", StringComparison.Ordinal);

    private static string Lines(IEnumerable<string> items) =>
        string.Concat(items.Select(i => Environment.NewLine + "    \"" + i + "\","));
}
