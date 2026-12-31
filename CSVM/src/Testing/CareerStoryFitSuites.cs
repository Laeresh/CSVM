using System;
using System.Linq;
using CSVM.Display;
using CSVM.Flight.Hud;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Menu.Original;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>
/// THE JOB's story on the CONTRACTS spread measured in the board's own face (PLAN-career-logbook G94). The page lays its lines
/// under the story's box (<see cref="CareerContractsSpread.Flow"/>), sized from an estimate of the wrap. The story's type is
/// already the smallest the renderer fits a block to, so this sweep holds the estimate to the real wrap.
/// </summary>
internal static class CareerStoryFitSuites
{
    // As long as a ship's name gets, in the face's widest letter.
    private static readonly string WideName = new('W', ShipNames.MaxLength);

    [Suite("career-story-fit",
        "a story the shipped prose pool writes for each employer's job against each of its enemies over each chapter's port, each "
        + "on its own seed, is laid out by THE JOB's composer and wrapped in the board's default face at 720p and 1440p: no story "
        + "draws taller than the box the page lays its lines under, and the widest mean glyph is noted against the estimate's share. "
        + "A story about a hull runs on the longest name of 40 seeds, and one about the gang's ship on a name of 20 wide letters. The "
        + "HUD's lines about a ship keep every word with such a name")]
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
            HudLinesFit(ctx);

            // The marker, the page and the briefing all draw a ship's name in this face. Its fallbacks count, so this is what a pilot sees.
            var names = Factions.Shipped.All.SelectMany(f => ShipNames.Shipped.PoolOf(f.Id)).Distinct().SelectMany(n => new[] { n, CareerDirector.RadioName(n) }).ToList();
            var undrawn = names.Where(n => n.Any(c => !font.HasChar(c))).ToList();
            ctx.Check(names.Count > 0 && undrawn.Count == 0, $"the face draws every letter of the {names.Count / 2} ship names, as written and in capitals ({string.Join(", ", undrawn)})");
        }
        finally
        {
            ctx.Host.RemoveChild(probe);
            probe.QueueFree();
        }
    }

    private static void Sweep(TestContext ctx, Font font)
    {
        var state = CareerState.New("Story Fit", 7, CareerTunes.Default.Sortie.StartingAirframes.Select((a, i) => CareerState.Starter(a, i, null)));
        var fits = new[] { (1280f, 720f), (2560f, 1440f) }.Select(v => BoardFit.For(v.Item1, v.Item2, BoardFit.WideWidth)).ToArray();
        var chapters = CareerPorts.All.Where(p => p.Biome == null).Select(p => p.World).Distinct().ToArray();
        int stories = 0, over = 0;
        ulong seed = 0;
        float perChar = 0f, worst = float.MinValue;
        string? tallest = null;
        void Measure(Contract contract, string what)
        {
            if (CareerContractsSpread.StoryLine(state, contract, CareerWeather.None) is not { } line)
            {
                return;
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
                    (worst, tallest) = (drawn - line.Height, $"{what}: {drawn:0.0} in {line.Height:0.0}");
                }
            }
        }

        foreach (var faction in Factions.Shipped.All)
        {
            // Each pairing its own seed, so the run draws across every template of the employer's kind and job.
            foreach (var (job, target, chapter) in faction.Jobs.SelectMany(j => faction.Enemies.DefaultIfEmpty(null!).SelectMany(t => chapters.Select(c => (j, t, c)))))
            {
                var contract = new Contract(1, job, EmployerKind.Nation, 3, 9999, 0, 30, ++seed, chapter, EmployerFaction: faction.Id, TargetFaction: target);
                Measure(contract, $"{faction.Id} {job} against {target} on {chapter}");
                if (chapter == chapters[0] && (job is JobType.ClientDefence or JobType.Escort or JobType.ZeppelinAssault or JobType.CargoRaid))
                {
                    bool enemy = job is JobType.ZeppelinAssault or JobType.CargoRaid;
                    var longest = Enumerable.Range(0, 40).Select(i => contract with { Seed = seed + ((ulong)i * 1000) }).MaxBy(c => ShipNames.Shipped.Of(c, enemy)!.Length)!;
                    Measure(longest, $"{faction.Id} {job} of the {ShipNames.Shipped.Of(longest, enemy)} on {chapter}");
                }
            }
        }

        // The gang's own ship, at its mooring at each port under each raid and under the bounty hunters.
        ctx.Check(state.Zeppelin.Rename(WideName), $"the gang's ship takes the longest name ({state.Zeppelin.Name})");
        int named = 0;
        foreach (var port in CareerPorts.All)
        {
            foreach (var kind in Enum.GetValues<DefenceKind>())
            {
                (state.Jobs.PendingDefence, state.Jobs.PendingDefenceKind) = (port, kind);
                Measure(state.Jobs.DefenceContract!, $"{kind} at {port.Id}");
                named += CareerProse.Shipped.Story(state, state.Jobs.DefenceContract!, 0)?.Contains("he " + WideName, StringComparison.Ordinal) == true ? 1 : 0;
            }

            var hunters = new Contract(1, JobType.Defence, EmployerKind.Nation, 3, 0, 0, 30, ++seed, port.World, Event: EventSortieKind.Hunters);
            Measure(hunters, $"the hunters at {port.Id}");
            named += CareerProse.Shipped.Story(state, hunters, 0)?.Contains("he " + WideName, StringComparison.Ordinal) == true ? 1 : 0;
        }

        ctx.Check(named >= CareerPorts.All.Count * 4, $"the stories of the gang's own ship name it ({named} at {CareerPorts.All.Count} ports)");
        ctx.Note($"widest mean glyph {perChar:0.000} of the authored size");
        ctx.Check(stories > 100, $"the sweep composed the pool's stories ({stories})");
        ctx.Same(0, over, $"no story draws past its box (closest: {tallest})");
    }

    // A line past the stack's two slots loses its end, so each one about a ship is posted with the longest name and read back.
    private static void HudLinesFit(TestContext ctx)
    {
        var stack = new HudMessages();
        ctx.Host.AddChild(stack);
        try
        {
            string name = CareerDirector.RadioName(WideName);
            var mission = MissionOf(WideName);
            var lines = new[]
                {
                    "the_zeppelin_is_lost", "the_transport_falls_its", "hook_up_on_the", "you_touch_down", "the_crane_hooks_you", "the_zeppelin_is_boarded", "the_zeppelin_opens_its",
                }
                .Select(key => Lines.Format("career_flight." + key, name))
                .Concat(new[] { ObjectiveKind.EscortHull, ObjectiveKind.DestroyZeppelin, ObjectiveKind.CaptureCargo }.SelectMany(kind =>
                    new[] { "primary", "primary_complete" }.Select(key => Lines.Format("career_flight." + key, CareerDirector.RadioOrder(new MissionObjective(kind, true), mission)))))
                .Concat(new[] { "career_flight.secondary", "career_flight.secondary_complete" }.Select(key => Lines.Format(key, CareerDirector.RadioOrder(new MissionObjective(ObjectiveKind.DestroyCannons, false), mission))))
                .ToList();
            foreach (string line in lines)
            {
                stack.Clear();
                stack.Post(line, HudMessages.Side.Neutral);
                string shown = string.Join(" ", Enumerable.Range(0, HudMessages.Slots).Select(stack.LineAt).OfType<string>());
                ctx.Check(shown == line && line.Contains("THE " + name, StringComparison.Ordinal), $"the HUD shows the whole of '{line}' ({shown})");
            }
        }
        finally
        {
            ctx.Host.RemoveChild(stack);
            stack.QueueFree();
        }
    }

    // A sortie whose hulls both sail under `name`; the lines read nothing else of it.
    private static MissionSpec MissionOf(string name) => new()
    {
        Job = JobType.Escort,
        Threat = 1,
        Seed = 1,
        Centre = Vector3.Zero,
        PlayerStart = Vector3.Zero,
        PlayerHeadingDeg = 0f,
        WingmanSeats = 0,
        Enemies = Array.Empty<EnemyFlight>(),
        Targets = Array.Empty<TargetPlacement>(),
        Objectives = Array.Empty<MissionObjective>(),
        ReserveTrigger = ReserveTrigger.TimeElapsed,
        ReserveDelaySeconds = 0,
        Budget = 0,
        Spent = 0,
        ClientName = name,
        EnemyZeppelinName = name,
    };
}
