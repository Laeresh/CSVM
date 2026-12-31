using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using CSVM.Testing;
using Xunit;

namespace CSVM.Tests;

[Trait("Tier", "Quick")]
public sealed class SuiteCatalogTests
{
    private static string[] Names => TestHarness.All.Select(suite => suite.Name).ToArray();

    [Fact]
    public void Every_registered_suite_is_named_once_and_described()
    {
        var suites = TestHarness.All;

        Assert.NotEmpty(suites);
        Assert.All(suites, suite => Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", suite.Name));
        Assert.All(suites, suite => Assert.NotEmpty(suite.What.Trim()));
        Assert.Equal(suites.Count, Names.Distinct().Count());
    }

    [Fact]
    public void The_registry_is_ordered_by_name()
    {
        // Not presentation: SuiteShards breaks balancer ties on registry position and sorts each
        // shard by it, so a rerun divides the same way only while this order is fixed.
        Assert.Equal(Names.OrderBy(name => name, StringComparer.Ordinal).ToArray(), Names);
    }

    [Fact]
    public void Every_weighted_name_is_a_registered_suite()
    {
        string path = Path.Combine(TestData.RepoRoot, "analysis", "engine-suite-weights.json");
        var weights = SuiteShards.Load(path);
        var registered = Names.ToHashSet(StringComparer.OrdinalIgnoreCase);

        // A missing file loads as Empty, which would let every assertion below pass over nothing.
        Assert.True(File.Exists(path), $"the weights file is committed and must be readable: {path}");
        Assert.NotEmpty(weights.Seconds);
        Assert.All(weights.Seconds.Keys, name => Assert.Contains(name, registered));
        Assert.All(weights.Groups.SelectMany(group => group), name => Assert.Contains(name, registered));
    }

    [Fact]
    public void The_quick_tier_is_a_registered_subset()
    {
        var names = Names.ToHashSet();

        Assert.NotEmpty(SuiteCatalog.QuickTier);
        Assert.All(SuiteCatalog.QuickTier, name => Assert.Contains(name, names));
        Assert.Equal(SuiteCatalog.QuickTier.Count, SuiteCatalog.QuickTier.Distinct().Count());
        // puffer-modes covers the emitter runtime end to end for a fraction of the wall time.
        Assert.DoesNotContain("emitter-lifetime", SuiteCatalog.QuickTier);
        Assert.Null(SuiteCatalog.Tier("nosuchtier"));
    }

    [Fact]
    public void The_ci_tier_is_a_sorted_registered_subset_where_a_skip_fails()
    {
        var names = Names.ToHashSet();

        Assert.NotEmpty(SuiteCatalog.CiTier);
        Assert.All(SuiteCatalog.CiTier, name => Assert.Contains(name, names));
        Assert.Equal(SuiteCatalog.CiTier.OrderBy(n => n, StringComparer.Ordinal).Distinct().ToArray(),
            SuiteCatalog.CiTier.ToArray());
        // Each needs an environment CI lacks: an IPv6 loopback, or an OS shell to open a folder.
        Assert.DoesNotContain("enet-dual-stack", SuiteCatalog.CiTier);
        Assert.DoesNotContain("enet-stable-ipv6-reply", SuiteCatalog.CiTier);
        Assert.DoesNotContain("build-stamp-focus", SuiteCatalog.CiTier);

        Assert.True(SuiteCatalog.Tier("ci")!.SkipFails);
        Assert.Same(SuiteCatalog.CiTier, SuiteCatalog.Tier("CI")!.Suites);
        Assert.False(SuiteCatalog.Tier("quick")!.SkipFails);
    }

    [Fact]
    public void The_release_tier_is_a_sorted_registered_subset_the_gate_lane_leaves_out()
    {
        var names = Names.ToHashSet();

        Assert.NotEmpty(SuiteCatalog.ReleaseTier);
        Assert.All(SuiteCatalog.ReleaseTier, name => Assert.Contains(name, names));
        Assert.Equal(SuiteCatalog.ReleaseTier.OrderBy(n => n, StringComparer.Ordinal).Distinct().ToArray(),
            SuiteCatalog.ReleaseTier.ToArray());
        // The quick tier and CI run their suites whatever the lane, so neither may hold one.
        Assert.All(SuiteCatalog.ReleaseTier, name => Assert.DoesNotContain(name, SuiteCatalog.QuickTier));
        Assert.All(SuiteCatalog.ReleaseTier, name => Assert.DoesNotContain(name, SuiteCatalog.CiTier));

        Assert.True(SuiteRender.TakeGate("tier:quick, LANE:gate,weapons", out string rest));
        Assert.Equal("tier:quick,weapons", rest);
        Assert.False(SuiteRender.TakeGate("stunt-race-bot-gate", out rest));
        Assert.Equal("stunt-race-bot-gate", rest);
    }

    [Fact]
    public void The_headless_limits_name_registered_suites_off_the_ci_tier()
    {
        string path = Path.Combine(TestData.RepoRoot, "analysis", "headless-limits.json");
        using var limits = JsonDocument.Parse(File.ReadAllText(path));
        string[] headlessOnly = limits.RootElement.GetProperty("headlessOnly").EnumerateObject().Select(p => p.Name).ToArray();
        string[] patterns = limits.RootElement.GetProperty("headlessEngineErrors").EnumerateObject().Select(p => p.Name).ToArray();
        var registered = Names.ToHashSet();

        Assert.NotEmpty(headlessOnly);
        Assert.All(headlessOnly, name => Assert.Contains(name, registered));
        // The CI job runs headless, so a suite that cannot pass there would hold it red for good.
        Assert.All(headlessOnly, name => Assert.DoesNotContain(name, SuiteCatalog.CiTier));
        Assert.NotEmpty(patterns);
        Assert.All(patterns, pattern => Assert.NotNull(new Regex(pattern)));

        // The release template's own lines excuse no run of the editor binary, and no connection of the game's.
        string release = Assert.Single(limits.RootElement.GetProperty("releaseEngineErrors").EnumerateObject()).Name;
        const string line = "ERROR: Attempt to disconnect a nonexistent connection from 'root:<Window#24276632925>'. Signal: 'focus_entered', callable: ''. at: _disconnect (core/object/object.cpp:1643)";
        Assert.Matches(release, line);
        Assert.Matches(release, "ERROR: Signal 'tree_exited' is already connected to given callable '' in that object. at: connect (core/object/object.cpp:1561)");
        Assert.DoesNotMatch(release, line.Replace("callable: ''", "callable: 'Delegate::Invoke'", StringComparison.Ordinal));
        Assert.DoesNotMatch(release, line.Replace("focus_entered", "pressed", StringComparison.Ordinal));
        Assert.All(SuiteRender.Load(path)!.EngineErrors, e => Assert.DoesNotMatch(e.Pattern, line));

        // Each windowed suite sits in one map, so its reason says which way it needs the renderer.
        string[] windowed = SuiteRender.WindowedMaps
            .SelectMany(map => limits.RootElement.GetProperty(map).EnumerateObject().Select(p => p.Name)).ToArray();
        Assert.All(windowed, name => Assert.Contains(name, registered));
        Assert.Equal(windowed.Length, windowed.Distinct().Count());
    }

    [Fact]
    public void Only_a_tier_term_whose_tier_says_so_makes_a_skip_fail()
    {
        var ci = TestHarness.SkipFailures("tier:ci");
        Assert.Equal(SuiteCatalog.CiTier.Count, ci.Count);
        Assert.All(SuiteCatalog.CiTier, name => Assert.Equal("tier:ci", ci[name]));

        // The local battery's selectors keep SKIP as a non-failure, a listed suite named alone too.
        Assert.Empty(TestHarness.SkipFailures(""));
        Assert.Empty(TestHarness.SkipFailures("tier:quick"));
        Assert.Empty(TestHarness.SkipFailures($"suite:{SuiteCatalog.CiTier[0]}"));
        Assert.Empty(TestHarness.SkipFailures(SuiteCatalog.CiTier[0]));
        Assert.Empty(TestHarness.SkipFailures("tier:nosuchtier"));

        // A union refuses a skip only from the ci tier's own members.
        var union = TestHarness.SkipFailures("suite:chapter-census, tier:ci");
        Assert.False(union.ContainsKey("chapter-census"));
        Assert.Equal(SuiteCatalog.CiTier.Count, union.Count);
    }

    [Fact]
    public void An_exact_term_selects_one_suite_and_a_substring_still_selects_many()
    {
        var exact = TestHarness.Select(TestHarness.All, "suite:weapons-fire", out var unmatched);
        Assert.Equal(new[] { "weapons-fire" }, exact.Select(s => s.Name));
        Assert.Empty(unmatched);

        var substring = TestHarness.Select(TestHarness.All, "puffer", out unmatched);
        Assert.True(substring.Count > 1);
        Assert.All(substring, suite => Assert.Contains("puffer", suite.Name));
        Assert.Empty(unmatched);
    }

    [Fact]
    public void The_tier_term_selects_the_tier_in_registry_order()
    {
        var selected = TestHarness.Select(TestHarness.All, "tier:quick", out var unmatched);

        Assert.Empty(unmatched);
        Assert.Equal(SuiteCatalog.QuickTier.Count, selected.Count);
        Assert.Equal(
            Names.Where(n => SuiteCatalog.QuickTier.Contains(n)).ToArray(),
            selected.Select(s => s.Name).ToArray());

        var ci = TestHarness.Select(TestHarness.All, "tier:ci", out unmatched);
        Assert.Empty(unmatched);
        Assert.Equal(SuiteCatalog.CiTier, ci.Select(s => s.Name).ToArray());
    }

    [Fact]
    public void Several_terms_union_and_a_term_matching_nothing_is_reported()
    {
        var union = TestHarness.Select(TestHarness.All, "suite:weapons-fire, suite:air-to-air",
            out var unmatched);
        Assert.Equal(new[] { "air-to-air", "weapons-fire" }, union.Select(s => s.Name));
        Assert.Empty(unmatched);

        // A near miss on an exact name, a substring nothing carries, and an unregistered tier: each
        // is a typo the run must refuse rather than silently narrow itself over.
        TestHarness.Select(TestHarness.All, "suite:weapons", out var missedExact);
        Assert.Equal(new[] { "suite:weapons" }, missedExact);
        TestHarness.Select(TestHarness.All, "no-such-suite", out var missedSubstring);
        Assert.Equal(new[] { "no-such-suite" }, missedSubstring);
        TestHarness.Select(TestHarness.All, "tier:nosuchtier", out var missedTier);
        Assert.Equal(new[] { "tier:nosuchtier" }, missedTier);

        // One good term does not excuse the bad one beside it.
        var partial = TestHarness.Select(TestHarness.All, "suite:weapons-fire,no-such-suite",
            out var mixed);
        Assert.Equal(new[] { "weapons-fire" }, partial.Select(s => s.Name));
        Assert.Equal(new[] { "no-such-suite" }, mixed);
    }
}
