using System;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Menu.Original;
using Godot;

namespace CSVM.Testing;

/// <summary>The scenario editor's order sheet, laid out over a real <see cref="ScenarioEditorScreen"/>.</summary>
internal static class ScenarioEditorSuites
{
    [Suite("scenario-editor-world-row",
        "the scenario editor's order sheet over a generated map lays its World row out as one line: the row, which also holds "
        + "the seed and REROLL, stands as tall as the Job row, its heading stands on one line, and it fits the sheet's width")]
    internal static void WorldRow(TestContext ctx)
    {
        var library = ScenarioLibrary.Current;
        string folder = Directory.CreateDirectory(Path.Combine(ctx.ScratchDir, "scenario-editor-" + Guid.NewGuid().ToString("N"))).FullName;
        // The window the issue was seen at, which the editor reads its fit from.
        var layer = new SubViewport { Name = "scenario_editor_suite", Size = new Vector2I(1280, 720), Disable3D = true };
        ctx.Host.AddChild(layer);
        try
        {
            var scenario = new Scenario(
                "World row", "appalachia", 1, JobType.Patrol, string.Empty, ScenarioPlacement.Here, null, Array.Empty<string?>(),
                Array.Empty<ScenarioMarker>(), new[] { new ScenarioFlight("Bloodhawk", 3, "Blake Aviation", 1, SkillTier.Regular, null) },
                ReserveTrigger.HalfFirstWaveDown, null, null, Array.Empty<ScenarioFlight>(), null, null);
            ScenarioLibrary.Current = ScenarioLibrary.Open(ScenarioLibrary.ShippedRoot, folder, ModPlanes.Current);
            string id = ScenarioLibrary.Current.Save(null, scenario, ModPlanes.Current);
            ScenarioLibrary.Current = ScenarioLibrary.Open(ScenarioLibrary.ShippedRoot, folder, ModPlanes.Current);

            var editor = new ScenarioEditorScreen(ctx.DataRoot, ctx.Data, id);
            layer.AddChild(editor);
            PauseBoardSuites.Settle(editor);

            var world = RowHeaded(editor, "World");
            var job = RowHeaded(editor, "Job");
            ctx.Check(world != null && job != null, $"the order sheet holds a World row and a Job row");
            if (world == null || job == null)
            {
                return;
            }

            var heading = (Label)world.GetChild(0);
            ctx.Check(world.GetChildCount() == 4, $"the World row holds the heading, the world list, the seed and REROLL ({world.GetChildCount()} children)");
            ctx.Check(Mathf.Abs(world.Size.Y - job.Size.Y) <= 1f,
                $"the World row stands as tall as the Job row (World {world.Size.Y:0.#} px, Job {job.Size.Y:0.#} px)");
            ctx.Check(heading.GetLineCount() == 1,
                $"the World heading stands on one line ({heading.GetLineCount()} lines, {heading.Size.X:0.#} x {heading.Size.Y:0.#} px)");

            // A row wider than its room grows the scroll area past the paper. The offsets keep the placed width.
            var scroll = world.GetParent().GetParent<ScrollContainer>();
            var bar = scroll.GetVScrollBar();
            float room = scroll.OffsetRight - scroll.OffsetLeft - (bar.Visible ? bar.Size.X : 0f);
            ctx.Check(world.GetCombinedMinimumSize().X <= room,
                $"the World row fits the sheet's width (needs {world.GetCombinedMinimumSize().X:0.#} of {room:0.#} px)");
        }
        finally
        {
            ScenarioLibrary.Current = library;
            layer.QueueFree();
        }
    }

    [Suite("scenario-editor-weather-row",
        "the scenario editor's order sheet offers a Weather pick of the map's kinds, live on a chapter as on a biome: plains lists "
        + "its five with the saved sandstorm picked, and C2 lists the chapter's six with as authored first and picked")]
    internal static void WeatherRow(TestContext ctx)
    {
        var library = ScenarioLibrary.Current;
        string folder = Directory.CreateDirectory(Path.Combine(ctx.ScratchDir, "scenario-editor-" + Guid.NewGuid().ToString("N"))).FullName;
        var layer = new SubViewport { Name = "scenario_editor_weather_suite", Size = new Vector2I(1280, 720), Disable3D = true };
        ctx.Host.AddChild(layer);
        try
        {
            var plains = new Scenario(
                "Weather row", "plains", 1, JobType.Patrol, string.Empty, ScenarioPlacement.Here, null, Array.Empty<string?>(),
                Array.Empty<ScenarioMarker>(), new[] { new ScenarioFlight("Bloodhawk", 3, "Blake Aviation", 1, SkillTier.Regular, null) },
                ReserveTrigger.HalfFirstWaveDown, null, null, Array.Empty<ScenarioFlight>(), null, null, Weather: Mech3.Generated.BiomeProfile.WeatherKind.Sandstorm);
            foreach (var (scenario, picked) in new[] { (plains, 4), (plains with { Map = "C2", Seed = null, Weather = null }, 0) })
            {
                ScenarioLibrary.Current = ScenarioLibrary.Open(ScenarioLibrary.ShippedRoot, folder, ModPlanes.Current);
                string id = ScenarioLibrary.Current.Save(null, scenario, ModPlanes.Current);
                ScenarioLibrary.Current = ScenarioLibrary.Open(ScenarioLibrary.ShippedRoot, folder, ModPlanes.Current);
                var editor = new ScenarioEditorScreen(ctx.DataRoot, ctx.Data, id);
                layer.AddChild(editor);
                PauseBoardSuites.Settle(editor);

                var pick = RowHeaded(editor, "Weather")?.GetChildren().OfType<OptionButton>().FirstOrDefault();
                var items = pick == null ? Array.Empty<string>() : Enumerable.Range(0, pick.ItemCount).Select(pick.GetItemText).ToArray();
                ctx.Check(pick != null && !pick.Disabled && items.Length == Scenario.WeatherKinds(scenario.Map).Count && pick.Selected == picked,
                    $"{scenario.Map}: a live Weather pick of {Scenario.WeatherKinds(scenario.Map).Count} kinds with item {picked} picked ({string.Join(", ", items)}; picked {pick?.Selected})");
                editor.QueueFree();
            }
        }
        finally
        {
            ScenarioLibrary.Current = library;
            layer.QueueFree();
        }
    }

    // The order sheet's row whose first child is the heading reading text.
    private static HBoxContainer? RowHeaded(Node node, string text)
    {
        if (node is HBoxContainer row && row.GetChildCount() > 0 && row.GetChild(0) is Label { Text: var t } && t == text)
        {
            return row;
        }

        return node.GetChildren().Select(c => RowHeaded(c, text)).FirstOrDefault(r => r != null);
    }
}
