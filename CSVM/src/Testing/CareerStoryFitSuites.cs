using System;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Menu.Original;
using Godot;

namespace CSVM.Testing;

/// <summary>
/// THE JOB's story on the CONTRACTS spread measured in the board's own face (PLAN-career-logbook G94). The page lays its lines
/// under the story's box (<see cref="CareerContractsSpread.Flow"/>), sized from an estimate of the wrap. The story's type is
/// already the smallest the renderer fits a block to, so this sweep holds the estimate to the real wrap.
/// </summary>
internal static class CareerStoryFitSuites
{
    [Suite("career-story-fit",
        "a story the shipped prose pool writes for each employer's job against each of its enemies over each chapter's port, each "
        + "on its own seed, is laid out by THE JOB's composer and wrapped in the board's default face at 720p and 1440p: no story "
        + "draws taller than the box the page lays its lines under, and the widest mean glyph is noted against the estimate's share")]
    internal static void CareerStoryFit(TestContext ctx)
    {
        var probe = new Control();
        ctx.Host.AddChild(probe);
        try
        {
            if (probe.GetThemeDefaultFont() is not { } font)
            {
                throw new SuiteSkippedException("the default theme carries no font to measure with");
            }

            Sweep(ctx, font);

            // The marker, the page and the briefing all draw a ship's name in this face. Its fallbacks count, so this is what a pilot sees.
            var names = Factions.Shipped.All.SelectMany(f => ShipNames.Shipped.PoolOf(f.Id)).Distinct().ToList();
            var undrawn = names.Where(n => n.Any(c => !font.HasChar(c))).ToList();
            ctx.Check(names.Count > 0 && undrawn.Count == 0, $"the face draws every letter of the {names.Count} ship names ({string.Join(", ", undrawn)})");
        }
        finally
        {
            ctx.Host.RemoveChild(probe);
            probe.QueueFree();
        }
    }

    private static void Sweep(TestContext ctx, Font font)
    {
        var state = CareerState.New("Story Fit", 7, CareerTunes.Default.StartingAirframes.Select((a, i) => CareerState.Starter(a, i, null)));
        var fits = new[] { (1280f, 720f), (2560f, 1440f) }.Select(v => BoardFit.For(v.Item1, v.Item2, BoardFit.WideWidth)).ToArray();
        var chapters = CareerPorts.All.Where(p => p.Biome == null).Select(p => p.World).Distinct().ToArray();
        int stories = 0, over = 0;
        ulong seed = 0;
        float perChar = 0f, worst = float.MinValue;
        string? tallest = null;
        foreach (var faction in Factions.Shipped.All)
        {
            // Each pairing its own seed, so the run draws across every template of the employer's kind and job.
            foreach (var (job, target, chapter) in faction.Jobs.SelectMany(j => faction.Enemies.DefaultIfEmpty(null!).SelectMany(t => chapters.Select(c => (j, t, c)))))
            {
                var contract = new Contract(1, job, EmployerKind.Nation, 3, 9999, 0, 30, ++seed, chapter, EmployerFaction: faction.Id, TargetFaction: target);
                if (CareerContractsSpread.StoryLine(state, contract, CareerWeather.None) is not { } line)
                {
                    continue;
                }

                stories++;
                foreach (var fit in fits)
                {
                    var fitted = ComposedBoardView.Fitted(fit, font, line);
                    float drawn = ComposedBoardView.Block(fit, font, fitted);
                    float wide = font.GetStringSize(line.Text, HorizontalAlignment.Left, -1f, Mathf.RoundToInt(fit.Length(fitted.Size))).X / fit.Scale;
                    perChar = Math.Max(perChar, wide / line.Text.Length / line.Size);
                    over += drawn > line.Height ? 1 : 0;
                    if (drawn - line.Height > worst)
                    {
                        (worst, tallest) = (drawn - line.Height, $"{faction.Id} {job} against {target} on {chapter}: {drawn:0.0} in {line.Height:0.0}");
                    }
                }
            }
        }

        ctx.Note($"widest mean glyph {perChar:0.000} of the authored size");
        ctx.Check(stories > 100, $"the sweep composed the pool's stories ({stories})");
        ctx.Same(0, over, $"no story draws past its box (closest: {tallest})");
    }
}
