using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using CSVM.Mech3;
using Godot;
using Clock = CSVM.Testing.AiWaveLaunchHitchSuites.ThreadCpuClock;

namespace CSVM.Testing;

/// <summary>What a zeppelin's first fire and falling-engine effects cost the frame they land on,
/// over C4/M05's built world. Each is a library-root callee, built and indexed on its first call
/// mid-flight. The build and the lookups after it are judged by the node-table rows they scan,
/// the same on every machine. The CPU milliseconds are only logged. A cleared
/// find cache makes each of those lookups pay a whole-table scan.</summary>
internal static class ZeppelinLibraryCopyHitchSuites
{
    private const string Chapter = "C4";
    private const string Mission = "M05";
    private const string Zep = "cargozep3";

    // A copy may scan at most this many whole tables' worth of rows. The fault it guards, one
    // scan per RESET_STATE definition, reads hundreds.
    private const double CopyTablesBar = 1.0;

    // How many of the program's definition names are asked again after each copy.
    private const int LookupCount = 200;

    // The callees a gasbag loss and the engine losses after it build first, in the order they land.
    private static readonly string[] Callees =
    {
        "zep_skin_fire1", "partial_damage", "cgleng_destroyed.flt", "zep_eng_boom",
        "cgreng_destroyed.flt", "zep_skin_fire4",
    };

    [Suite("zeppelin-library-copy-hitch",
        "what a zeppelin's first fire and falling-engine effect costs the frame it lands on: over "
        + "C4/M05's built world each library-root callee a gasbag or engine loss builds is made "
        + "through the session's own lazy builder, counting the node-table rows its lookups scan. Then "
        + "two hundred already-answered definition names are asked again, which may scan only the rows "
        + "the copy appended. A copy that rescans the node table per definition, or that "
        + "voids every memoized lookup, fails here")]
    internal static void ZeppelinLibraryCopyHitch(TestContext ctx)
    {
        var report = new StringBuilder();
        ctx.WithWorld(Chapter, collision: false, Mission, world => Drive(ctx, world, report));
        ctx.WriteArtifact($"test-zeppelin-library-copy-hitch-{Chapter}-{Mission}.txt", report.ToString());
    }

    private static void Drive(TestContext ctx, TestWorld world, StringBuilder report)
    {
        var runtime = world.Runtime;
        var build = runtime.ResolveLibraryRoot;
        var anchor = runtime.FindNodes(Zep).FirstOrDefault();
        ctx.Check(build != null && anchor != null,
            $"the {Chapter}/{Mission} world has a lazy library builder and '{Zep}' resolves");
        if (build == null || anchor == null)
        {
            return;
        }

        var names = world.Session.Program.Defs
            .Select(d => d.Name)
            .Where(n => !string.IsNullOrEmpty(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(LookupCount)
            .ToList();
        foreach (string name in names)
        {
            runtime.FindNodes(name);
        }

        double worstCopy = 0.0, worstLookup = 0.0;
        foreach (string callee in Callees)
        {
            var (rowsBefore, scannedBefore) = runtime.NameIndexWork;
            long mark = Clock.Now();
            var copy = build(callee, anchor, new object());
            double copyMs = Clock.Ms(Clock.Now() - mark);
            var (rowsAfter, scannedAfterCopy) = runtime.NameIndexWork;
            ctx.Check(copy != null, $"library root '{callee}' builds a copy");
            long copyScanned = scannedAfterCopy - scannedBefore;
            double copyTables = (double)copyScanned / rowsAfter;
            ctx.Check(copyTables <= CopyTablesBar,
                $"'{callee}' copy scans at most {CopyTablesBar:0.#} table(s) scanned={copyScanned} rows={rowsAfter}");

            mark = Clock.Now();
            foreach (string name in names)
            {
                runtime.FindNodes(name);
            }
            double lookupMs = Clock.Ms(Clock.Now() - mark);
            long lookupScanned = runtime.NameIndexWork.Scanned - scannedAfterCopy;
            long appended = (long)names.Count * (rowsAfter - rowsBefore);
            ctx.Check(lookupScanned <= appended,
                $"the {names.Count} lookups after '{callee}' scan only the appended rows scanned={lookupScanned} limit={appended}");
            worstCopy = Math.Max(worstCopy, copyMs);
            worstLookup = Math.Max(worstLookup, lookupMs);
            report.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{callee}: copy {copyMs:0.0} ms {copyScanned} rows ({copyTables:0.00} tables of {rowsAfter}), {names.Count} lookups after it {lookupMs:0.0} ms {lookupScanned} rows"));
        }

        ctx.Note($"on-thread CPU over {Callees.Length} callees, logged only: worst copy {worstCopy:0.0} ms, worst {names.Count}-name re-ask {worstLookup:0.0} ms, clock {Clock.Source}");
    }
}
