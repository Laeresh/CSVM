using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.UI.Boards;
using CSVM.UI.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>A paint job exported out of the editor and flown as a model pack. The patterns are noise the suite makes up, in the
/// original's names and sizes. The files go to the system's temp folder, since no export enters a git working tree.</summary>
internal static class PaintExportSuites
{
    private const string Suite = "paint-export";
    private const string Devastator = "player_pfighter";
    private const string Wing = "dev_wing";
    private const string WingTop = "left-wing-top";
    private const string Worn = "HUGHES";

    [Suite(Suite,
        "an exported pack paints each of the eleven aircraft texel for texel as the job does, whichever pattern it repaints, "
        + "with no paint job installed. The editor's Export button asks for the plane, the kind, the pattern and the folder, names the surface "
        + "copies a pack leaves out, and writes the open job with its unsaved stroke. An export that fails is shown and leaves "
        + "nothing. The header and the dialog fit 1024x768 in every language")]
    internal static void Export(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.ChapterTextures("C1"), $"C1 textures");
        using var textures = new TextureArchive(ctx.ChapterTextures("C1")!);
        var library = Noise(RofFiles.For(ctx.DataRoot));
        string root = Path.Combine(Path.GetTempPath(), $"csvm-paint-export-{System.Environment.ProcessId}");
        GameFileCopy.TryDelete(root);
        string folder = PaintJobs.FolderIn(root), packs = Path.Combine(root, "HDModels");
        Directory.CreateDirectory(packs);
        var job = Striped(ctx.Planes, textures, library);
        PaintJobFile.Save(job, Path.Combine(folder, "plain"));
        var copy = new PaintJob { Name = "Copies", Scale = 1, Colors = job.Colors };
        copy.Planes[Devastator] = new PaintJobPlane();
        var wing = copy.Planes[Devastator].Skins[Wing] = new PaintJobSkin(job.Planes[Devastator].Skins[Wing].Width, job.Planes[Devastator].Skins[Wing].Height);
        wing.Surfaces[WingTop] = new SortedDictionary<PaintLayer, PaintImage> { [PaintLayer.Paint] = Stripes(wing.Width, wing.Height) };
        PaintJobFile.Save(copy, Path.Combine(folder, "copies"));

        // Beside the run's other files too, so a probe can open it with --mods=.
        PaintJobFile.Save(copy, Path.Combine(PaintJobs.FolderIn(ctx.ScratchDir, Suite), "copies"));
        var (jobs, models) = (PaintJobs.Current, HdModels.Current);
        string language = Lines.Language;
        PaintEditor? editor = null;
        PaintEditor Open(string recovery)
        {
            Free(editor);
            editor = new PaintEditor(ctx.Data, ctx.DataRoot, folder, Path.Combine(root, recovery), null, "copies", () => { });
            ctx.Host.AddChild(editor);
            return editor;
        }

        try
        {
            PaintJobs.Current = PaintJobs.Open(folder, library.Skin);
            CheckPack(ctx, textures, library, job, packs);
            CheckDialog(ctx, Open("recovery"), root);
            foreach (string each in new[] { "en", "de", "ja" })
            {
                Lines.Use(each);
                CheckSizes(ctx, Open(each));
            }
        }
        finally
        {
            (PaintJobs.Current, HdModels.Current) = (jobs, models);
            Lines.Use(language);
            Free(editor);
            GameFileCopy.TryDelete(root);
        }
    }

    private static void CheckPack(TestContext ctx, TextureArchive textures, PatternLibrary library, PaintJob job, string packs)
    {
        var planes = StockAirframes.Nodes.Select(n => new PaintExportPlane(n, n, Skins(ctx.Planes, textures, n))).ToList();
        var scheme = new PaintScheme { Pattern = Worn, Color1 = new Color(0.8f, 0.1f, 0.1f), Color2 = new Color(0.1f, 0.2f, 0.6f), Color3 = new Color(0.9f, 0.9f, 0.8f) };
        var without = StockAirframes.Nodes.ToDictionary(n => n, n => Pixels(ctx.Planes, textures, library, scheme.Copy(), n));
        var painted = StockAirframes.Nodes.ToDictionary(n => n, n => Pixels(ctx.Planes, textures, library, PaintJobs.Current.Wear(scheme.Copy(), "plain", n), n));
        PaintExport.Write(packs, job, PaintExportKind.Pack, planes, Worn, library.Skin);
        HdModels.Current = HdModels.Open(Path.GetDirectoryName(packs)!, "HDModels");
        PaintJobs.Current = PaintJobs.Open(packs + "-no-jobs");
        foreach (string node in StockAirframes.Nodes)
        {
            var packed = Pixels(ctx.Planes, textures, library, scheme.Copy(), node);
            int same = packed.Zip(painted[node]).Count(p => p.First.AsSpan().SequenceEqual(p.Second)), changed = packed.Zip(without[node]).Count(p => !p.First.AsSpan().SequenceEqual(p.Second));
            ctx.Check(packed.Count == painted[node].Count && same == packed.Count && changed > 0,
                $"{node}: {same} of {painted[node].Count} textures under the pack are the job's, and {changed} are not {Worn}'s own");
        }

        HdModels.Current.Dispose();
        HdModels.Current = HdModels.Open(packs, "none");
        PaintJobs.Current = PaintJobs.Open(PaintJobs.FolderIn(Path.GetDirectoryName(packs)!), library.Skin);
    }

    private static void CheckDialog(TestContext ctx, PaintEditor editor, string root)
    {
        string files = Path.Combine(root, "files"), clone = Path.Combine(root, "clone");
        Directory.CreateDirectory(files);
        Directory.CreateDirectory(Path.Combine(clone, ".git"));
        var session = editor.Session!;
        var target = new PaintTarget(Wing);
        session.Document!.Begin(new PaintBrush(PaintLayer.Paint, 250, 10, 250));
        editor.Bench.Painting(session.Document.Line(target, 10, 10, 60, 30));
        session.Document.End();
        var want = session.Document.Finished(target);

        var form = Opened(editor);
        ctx.Check(editor.Dialog!.GetOkButton().Disabled && form.Kind == PaintExportKind.Pack, $"the dialog opens on a pack and waits for a folder");
        ctx.Check(form.LeftOut.Count == 1 && form.LeftOut[0].Contains(PaintSurfacePicker.NameOf(WingTop)), $"it names the surface a pack leaves out ({string.Join(", ", form.LeftOut)})");

        // ⚠ Never press Choose here: it opens a window of the system, which waits for a person.
        using (var picker = PaintExportForm.Picker(files))
        {
            ctx.Check(picker is { UseNativeDialog: true, FileMode: FileDialog.FileModeEnum.OpenDir }, $"the folder is chosen in the system's own window");
            picker.Free();
        }

        form.Take(files);
        Answer(editor);
        string made = Path.Combine(files, "Copies", "planes", Devastator, "paint", "FORTUNE", Wing + ".BM");
        ctx.Check(File.Exists(made) && PaintBitmap.Load(File.ReadAllBytes(made)) is { } bm && bm.ToBytes().AsSpan().SequenceEqual(want.ToBytes()),
            $"the pack holds the unsaved stroke ({editor.Messages.Text})");
        ctx.Check(session.Unsaved && editor.Messages.Text.Contains(Path.Combine(files, "Copies")), $"the work is still unsaved and the bar names the folder");

        form = Opened(editor);
        form.Pick(Devastator, PaintExportKind.Skins);
        ctx.Check(form.LeftOut.Count == 0, $"PNGs leave nothing out");
        form.Take(files);
        Answer(editor);
        ctx.Check(new[] { Wing, $"{Wing} {WingTop}" }.All(n => Directory.GetFiles(Path.Combine(files, "Copies-2"), n + ".png", SearchOption.AllDirectories).Length == 1), $"the copy is a PNG of its own, in a second folder");

        form = Opened(editor);
        form.Pick(Devastator, PaintExportKind.Layers);
        form.Take(files);
        editor.Dialog!.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
        editor.Leave();
        ctx.Check(editor.Dialog == null, $"the window stays until a running export is done");
        Finish(editor);
        ctx.Check(Directory.Exists(Path.Combine(files, "Copies-3")), $"and the export is whole ({editor.Messages.Text})");

        form = Opened(editor);
        form.Take(clone);
        Answer(editor);
        ctx.Check(editor.Messages.Visible && Directory.GetFileSystemEntries(clone).Length == 1, $"a git working tree is refused and stays as it was ({editor.Messages.Text})");
    }

    private static void CheckSizes(TestContext ctx, PaintEditor editor)
    {
        editor.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
        editor.Size = new Vector2(1024, 768);
        var form = Opened(editor);
        var dialog = editor.Dialog!;
        ctx.Check(dialog.Size.X <= 1024 && dialog.Size.Y <= 736, $"the dialog fits 1024x768 in {Lines.Language} ({dialog.Size})");
        ((ConfirmationDialog)dialog).GetCancelButton().EmitSignal(BaseButton.SignalName.Pressed);
        var needs = editor.Bench.GetParent().GetParent<Control>().GetCombinedMinimumSize();
        ctx.Check(needs.X <= 1024 && needs.Y <= 768, $"an open job fits 1024x768 in {Lines.Language} (needs {needs.X:0}x{needs.Y:0})");
    }

    private static void Free(PaintEditor? editor)
    {
        editor?.GetParent()?.RemoveChild(editor);
        editor?.QueueFree();
    }

    private static PaintExportForm Opened(PaintEditor editor)
    {
        Press(editor, Lines.Text("paint.export"));
        return editor.Dialog!.GetChildren().OfType<PaintExportForm>().Single();
    }

    // Presses Export in the dialog and waits for the files.
    private static void Answer(PaintEditor editor)
    {
        editor.Dialog!.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
        Finish(editor);
    }

    private static void Finish(PaintEditor editor)
    {
        for (int i = 0; i < 2000 && editor.Messages.Text == Lines.Text("paint.exporting"); i++)
        {
            Thread.Sleep(10);
            editor.Step(0);
        }
    }

    private static void Press(Node under, string label) =>
        under.FindChildren("*", nameof(Button), recursive: true, owned: false).OfType<Button>().First(b => b.Text == label).EmitSignal(BaseButton.SignalName.Pressed);

    private static List<string> Skins(GameZ planes, TextureArchive textures, string node) =>
        PlaneSurfaces.For(planes, planes.FindByName(node)!).Textures.Where(t => textures.Lookup(t) != null).Select(PlanePainter.SkinNameFor).ToList();

    // Every texture the built plane's painter made, in the order the build asked for them.
    private static List<byte[]> Pixels(GameZ planes, TextureArchive textures, PatternLibrary library, PaintScheme scheme, string node)
    {
        var builder = new PlaneBuilder(planes, textures, spinningProps: true, scheme: scheme, patterns: library);
        var model = builder.Build(node);
        try
        {
            return builder.Painter!.Painted.Select(t => t.GetImage().GetData()).ToList();
        }
        finally
        {
            model.Free();
        }
    }

    // Fortune and one other pattern for every skin Fortune has, each texel made up.
    private static PatternLibrary Noise(RofFiles game)
    {
        const string Fortune = "ASSETS/GRAPHICS/FORTUNE/";
        var shipped = PatternLibrary.Load(game);
        var files = new Dictionary<string, byte[]>();
        var random = new Random(12);
        foreach (string skin in game.Files.Where(f => f.StartsWith(Fortune, StringComparison.Ordinal) && f.EndsWith(".BM", StringComparison.Ordinal)).Select(f => Path.GetFileNameWithoutExtension(f)))
        {
            var size = shipped.Skin("FORTUNE", skin)!;
            foreach (string pattern in new[] { "FORTUNE", Worn })
            {
                byte[] texels = new byte[size.Width * size.Height * 10];
                random.NextBytes(texels);
                files[$"ASSETS/GRAPHICS/{pattern}/{skin}.BM"] = size.ToBytes()[..4].Concat(texels).ToArray();
            }
        }

        return PatternLibrary.Load(RofFiles.Of(files));
    }

    // Stripes at twice the size on all skins but every third, which the job leaves as they are.
    private static PaintJob Striped(GameZ planes, TextureArchive textures, PatternLibrary library)
    {
        var job = new PaintJob { Name = "Plain", Scale = 2, Colors = new[] { new byte[] { 200, 30, 30 }, new byte[] { 20, 40, 150 }, new byte[] { 230, 230, 210 } } };
        foreach (string node in StockAirframes.Nodes)
        {
            var part = job.Planes[node] = new PaintJobPlane();
            foreach (string skin in Skins(planes, textures, node).Where((s, i) => i % 3 != 2 && library.Skin("FORTUNE", s) != null).Append(node == Devastator ? Wing : null).OfType<string>().Distinct())
            {
                var texture = textures.Lookup(skin == "dev_fusalage1" ? "dev_fusalage" : skin)!;
                part.Skins[skin] = new PaintJobSkin(texture.Width, texture.Height);
                part.Skins[skin].Layers[PaintLayer.Paint] = Stripes(texture.Width * 2, texture.Height * 2);
            }
        }

        return job;
    }

    private static PaintImage Stripes(int width, int height)
    {
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            if (((i % width) + (i / width)) / 8 % 3 == 0)
            {
                (rgba[i * 4], rgba[(i * 4) + 1], rgba[(i * 4) + 2], rgba[(i * 4) + 3]) = (240, 190, 20, 200);
            }
        }

        return PaintImage.Edited(width, height, rgba)!;
    }
}
