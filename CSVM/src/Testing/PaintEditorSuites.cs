using System;
using System.IO;
using System.Linq;
using System.Threading;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using CSVM.UI.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The paint editor's window, opened from the hangar and on its own, over a paint folder and recovery folder in the
/// run's scratch. The jobs stay there, so a probe can open them with <c>--mods=</c>.</summary>
internal static class PaintEditorSuites
{
    private const string Suite = "paint-editor";
    private const string Devastator = "player_pfighter";
    private const string JobName = "Suite Shark";
    private const float Dt = 1f / 60f;

    [Suite(Suite,
        "the hangar's paint tab opens the paint editor on the plane being built, in its pattern and colours. A new job saves, "
        + "a save that fails is shown and keeps the work, leaving with unsaved work asks, and the hangar comes back with the "
        + "job picked. A second save shows on the hangar's 3D picture without a new pick. Unsaved work of a run that ended is "
        + "offered by the next one. Remove asks and leaves a folder that is no paint job alone. The window fits from "
        + "1024x768 to 3840x2160")]
    internal static void Window(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.ChapterTextures("C1"), $"C1 textures");
        MenuSuiteHost.RequireLayout(ctx);
        var layout = OriginalAvailability.Load(ctx.DataRoot, out var why);
        ctx.Check(layout != null, $"the install's layout passes the availability check ({why ?? "ok"})");
        if (layout == null)
        {
            return;
        }

        var library = PatternLibrary.Load(RofFiles.For(ctx.DataRoot));
        string root = Path.Combine(ctx.ScratchDir, Suite), recovery = Path.Combine(root, "recovery");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        string folder = PaintJobs.FolderIn(root);
        Directory.CreateDirectory(Path.Combine(folder, "My Photos"));
        File.WriteAllText(Path.Combine(folder, "My Photos", "holiday.txt"), "x");
        var previous = PaintJobs.Current;
        bool wasEnhanced = GraphicsMode.Enhanced;
        var store = MenuSuiteHost.ScratchPlanes(ctx, Suite);
        var registry = new PresentationRegistry();
        registry.Register(PresentationId.Original, () => new OriginalPresentation(
            ctx.Host, ctx.DataRoot, layout, string.Empty, new MenuInput { Keyboard = true }, data: ctx.Data)
        {
            Planes = store,
        });
        var host = new MenuHost(registry, new MenuSuiteHost.SilentMenuAudio(), _ => { });
        MenuSuiteHost.AddFeatures(host, ctx.DataRoot, ctx.Data);
        host.AddSeat(new StillSeat());
        PaintEditor? editor = null;
        host.Held = () => editor != null;
        PaintEditor Opened(PaintVisit? visit, string? job)
        {
            editor = new PaintEditor(ctx.Data, ctx.DataRoot, folder, recovery, visit, job, () => Free(ref editor));
            ctx.Host.AddChild(editor);

            // Off at first. The window has the most to hold with it on.
            editor.Bench.Layers.Texture.ButtonPressed = true;
            return editor;
        }

        host.Features.Get<HangarFeature>().PaintEditor = visit => Opened(visit, null);
        try
        {
            GraphicsMode.Set(false);
            PaintJobs.Current = PaintJobs.Open(folder, library.Skin);
            host.Select("original");
            host.Show(MenuReturnDestination.TopLevel);
            if (host.Active is not OriginalPresentation { Shell: { } shell } presentation)
            {
                ctx.Check(false, $"Show activates Original ({host.Active?.Id})");
                return;
            }

            CheckVisit(ctx, host, presentation, shell, () => editor, folder);
            CheckRecovery(ctx, () => Opened(null, JobName), () => Opened(null, null), () => Free(ref editor), recovery);
            CheckRemove(ctx, Opened(null, null), folder);
            CheckSizes(ctx, editor!);
        }
        finally
        {
            Free(ref editor);
            PaintJobs.Current = previous;
            GraphicsMode.Set(wasEnhanced);
            host.Deactivate();
            Input.MouseMode = Input.MouseModeEnum.Visible;
            MenuSuiteHost.DropScratchPlanes(ctx, Suite);
        }
    }

    private static void CheckVisit(TestContext ctx, MenuHost host, OriginalPresentation presentation, OriginalShell shell, Func<PaintEditor?> editor, string folder)
    {
        var hangar = host.Features.Get<HangarFeature>();
        shell.OpenHangarTab(OriginalScreen.HangarPaint, "Suite Painted");
        hangar.PickAirframe(StockAirframes.IdOf(Devastator)!.Value);
        if (hangar.DefaultsAsk != null)
        {
            hangar.AnswerDefaultsAsk(false);
        }

        HangarPaint.SetColour(hangar.Scratch, 0, 3);
        var worn = hangar.Scratch.Colour1;
        PressEdit(shell);
        ctx.Check(editor()?.Dialog is ConfirmationDialog, $"the paint tab's Edit button opens the editor asking for a new job");
        if (editor() is not { Dialog: { } start } first)
        {
            return;
        }

        ctx.Check(start.GetOkButton().Disabled, $"a job without a name cannot be made");
        var name = Find<LineEdit>(start)!;
        name.Text = JobName;
        name.EmitSignal(LineEdit.SignalName.TextChanged, JobName);
        Answer(start.GetOkButton());
        ctx.Check(File.Exists(Path.Combine(folder, JobName, PaintJobFile.DefinitionFile)) && first.Session is { Plane: Devastator, Unsaved: false },
            $"the job is made in a folder of its name and opens on the {first.Session?.Plane}");
        if (first.Session is not { } session)
        {
            return;
        }

        ctx.Check(session.Job is { Scale: 4 } made && made.Colors[0].SequenceEqual(new[] { worn.R, worn.G, worn.B }) && made.Planes[Devastator].Base == "FORTUNE",
            $"at 4x, in the build's pattern ({session.Job.Planes[Devastator].Base}) and colours");
        first.Step(Dt);
        ctx.Check(first.Bench.Texture.Picture is { } picture && picture.GetWidth() >= 256, $"the flat view shows the texture ({first.Bench.Texture.Picture?.GetWidth()} wide)");
        ctx.Check(first.Bench.Plane.Stage is { Model: not null, Shown.Node: Devastator }, $"the 3D view shows the plane");

        Paint(first);
        ctx.Check(session.Unsaved, $"painting is unsaved work");
        using (File.Open(Path.Combine(folder, JobName, PaintJobFile.DefinitionFile), FileMode.Open, System.IO.FileAccess.Read, FileShare.None))
        {
            ctx.Check(!first.Save() && first.Messages.Visible && session.Unsaved, $"a save that fails is shown and loses nothing ({first.Messages.Text})");
        }

        first.Leave();
        ctx.Check(editor() == first && first.Dialog != null, $"leaving with unsaved work asks");
        Answer(((ConfirmationDialog)first.Dialog!).GetCancelButton());
        ctx.Check(editor() == first && session.Unsaved, $"Cancel stays");
        first.Leave();
        Answer(first.Dialog!.GetOkButton());
        ctx.Check(editor() == null && hangar.Scratch.PaintJob == JobName, $"Save leaves, and the hangar has the job picked ({hangar.Scratch.PaintJob})");
        ctx.Check(PaintJobs.Current.Jobs[JobName].Planes[Devastator].Skins.Count == 1, $"with the painted texture in it");

        var stage = Settled(host, presentation);
        int repaints = stage?.Repaints ?? 0;
        ctx.Check(stage is { Shown.Job: JobName }, $"the hangar's 3D picture wears the job");
        PressEdit(shell);
        ctx.Check(editor() is { Dialog: null, Session.Id: JobName }, $"the Edit button then opens that job at once");
        if (editor() is { } second)
        {
            Paint(second);
            ctx.Check(second.Save(), $"a second save works");
            second.Leave();
        }

        ctx.Check(editor() == null && hangar.Scratch.PaintJob == JobName, $"leaving saved work asks nothing");
        stage = Settled(host, presentation);
        ctx.Check(stage?.Repaints == repaints + 1, $"the 3D picture takes the new paint of the job it already shows ({stage?.Repaints - repaints} repaint)");
    }

    private static void CheckRecovery(TestContext ctx, Func<PaintEditor> openJob, Func<PaintEditor> openList, Action free, string recovery)
    {
        var editor = openJob();
        ctx.Check(editor.Session != null && editor.Dialog == null, $"the editor opens a job by its id");
        Paint(editor);
        string copy = Path.Combine(recovery, JobName + ".zip");
        editor.Step(PaintSession.RestSeconds);
        ctx.Check(SpinWait.SpinUntil(() => File.Exists(copy), 20000), $"a rest writes the recovery copy");

        // What a killed run leaves: the copy and no goodbye.
        editor.Session!.KeepCopy();
        free();
        editor = openList();
        ctx.Check(editor is { Session: null, Dialog: not null }, $"the next start offers it ({editor.Dialog?.DialogText})");
        Answer(((ConfirmationDialog)editor.Dialog!).GetCancelButton());
        ctx.Check(editor is { Session: null, Dialog: null } && File.Exists(copy), $"Cancel keeps the copy");
        Press(editor.Jobs, Lines.Text("paint.open"));
        ctx.Check(editor is { Session: null, Dialog: not null } && File.Exists(copy), $"opening the job then asks again");
        Answer(editor.Dialog!.GetOkButton());
        ctx.Check(editor.Session is { Unsaved: true, Id: JobName }, $"Restore opens the job with its unsaved work");
        ctx.Check(editor.Save() && !File.Exists(copy), $"a save removes the copy");
        editor.Leave();
    }

    private static void CheckRemove(TestContext ctx, PaintEditor editor, string folder)
    {
        ctx.Check(editor is { Dialog: null, Session: null } && editor.Jobs.Picked == JobName, $"nothing is offered after a save, and the list shows the job");
        var list = Find<ItemList>(editor.Jobs)!;
        ctx.Check(editor.Jobs.Rows.Skip(1).SequenceEqual(PaintJobs.Current.Skipped.Select(s => s.Shown)) && list.ItemCount == 2 && !list.IsItemSelectable(1),
            $"then the folder that did not load, with its reason and not to be picked ({list.GetItemText(list.ItemCount - 1)})");
        Press(editor.Jobs, Lines.Text("paint.duplicate"));
        ctx.Check(PaintJobs.Current.Jobs.Count == 2 && editor.Jobs.Picked == JobName + " 2", $"Duplicate adds a copy ({editor.Jobs.Picked})");
        Press(editor.Jobs, Lines.Text("paint.remove"));
        ctx.Check(PaintJobs.Current.Jobs.Count == 2 && editor.Dialog != null, $"Remove asks first");
        Answer(editor.Dialog!.GetOkButton());
        ctx.Check(PaintJobs.Current.Jobs.Keys.SequenceEqual(new[] { JobName }) && !Directory.Exists(Path.Combine(folder, JobName + " 2")), $"and deletes the picked job alone");
        ctx.Check(File.Exists(Path.Combine(folder, "My Photos", "holiday.txt")), $"a folder that is no paint job stays");
    }

    // The list and an open job, at the smallest 4:3 window, the two 16:9 ends and 16:10.
    private static void CheckSizes(TestContext ctx, PaintEditor editor)
    {
        Press(editor.Jobs, Lines.Text("paint.open"));
        editor.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        foreach (var size in new[] { new Vector2(1024, 768), new Vector2(1280, 720), new Vector2(1280, 800), new Vector2(3840, 2160) })
        {
            editor.Size = size;
            var needs = editor.Bench.GetParent().GetParent<Control>().GetCombinedMinimumSize();
            ctx.Check(needs.X <= size.X && needs.Y <= size.Y, $"an open job fits {size.X:0}x{size.Y:0} (needs {needs.X:0}x{needs.Y:0})");
        }
    }

    private static UI.Hangar.HangarPreviewStage? Settled(MenuHost host, OriginalPresentation presentation)
    {
        for (int i = 0; i < 200; i++)
        {
            host.Tick(Dt);
            Thread.Sleep(5);
        }

        return presentation.PlanePreview;
    }

    private static void PressEdit(OriginalShell shell)
    {
        shell.Compose();
        ((IOriginalScreenHost)shell).FocusKey(OriginalHangarScreen.PaintEditKey);
        shell.Step(new MenuCommands { Accept = true });
    }

    // A red stroke on the picked texture, as a tool paints one.
    private static void Paint(PaintEditor editor)
    {
        var document = editor.Session!.Document!;
        var target = document.Targets.First(t => t.Surface == null && t.Skin == editor.Bench.Skins.Skin);
        document.Begin(new PaintBrush(PaintLayer.Paint, 220, 30, 30));
        editor.Bench.Painting(document.Line(target, 20, 20, 200, 60));
        document.End();

    }

    private static void Press(Node under, string label) => Answer(Find<Button>(under, b => b.Text == label)!);

    private static void Answer(Button button) => button.EmitSignal(BaseButton.SignalName.Pressed);

    private static T? Find<T>(Node under, Func<T, bool>? like = null)
        where T : Node => under.FindChildren("*", typeof(T).Name, recursive: true, owned: false).OfType<T>().FirstOrDefault(n => like?.Invoke(n) != false);

    private static void Free(ref PaintEditor? editor)
    {
        var gone = editor;
        editor = null;
        gone?.GetParent()?.RemoveChild(gone);
        gone?.QueueFree();
    }

    // The suite steps the shell itself, so its seat never has a frame.
    private sealed class StillSeat : IMenuInputSource
    {
        public string DeviceLabel => "silent";

        public bool CapturingText { get; set; }

        public MenuCommands Poll(float dt) => MenuCommands.None;

        public void Prime()
        {
        }
    }
}
