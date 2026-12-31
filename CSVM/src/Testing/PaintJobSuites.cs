using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Bindings;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Paint jobs as the screens offer them and the planes wear them, over jobs the suite makes up and writes
/// to the run's scratch. The folder stays there, so a probe can open it with <c>--mods=</c>.</summary>
internal static class PaintJobSuites
{
    private const string Suite = "paint-job-worn";
    private const string Striped = "suite_stripes";
    private const string FuryOnly = "FORTUNE";
    private const string Uncovered = "player_bhawk";
    private const string Devastator = "player_pfighter";
    private const string Wing = "dev_wing";
    private const string WingTop = "left-wing-top";
    private const float Dt = 1f / 60f;

    [Suite(Suite,
        "a made-up paint job on ten of the eleven aircraft and one on the Fury alone, the second named after a pattern: the "
        + "hangar's paint list and the career refit's offer each after the patterns on the planes it covers and nowhere else, a "
        + "picked job shows on the 3D preview under Original graphics too, the saved plane reads back with it and the built "
        + "plane wears its skins and its surface copy. Two jobs never share an AI painter. With the folder gone the plane flies "
        + "Fortune in the same colours while the save still names the job")]
    internal static void Worn(TestContext ctx)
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
        string folder = PaintJobs.FolderIn(ctx.ScratchDir, Suite);
        WriteJobs(ctx.Planes, library, folder);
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
        host.AddSeat(new SilentSeat());
        try
        {
            GraphicsMode.Set(false);
            PaintJobs.Current = PaintJobs.Open(folder, library.Skin);
            ctx.Check(PaintJobs.Current.Jobs.Count == 2 && PaintJobs.Current.Skipped.Count == 0, $"both jobs load ({PaintJobs.Current.Jobs.Count})");
            host.Select("original");
            host.Show(MenuReturnDestination.TopLevel);
            if (host.Active is not OriginalPresentation { Shell: { } shell } presentation)
            {
                ctx.Check(false, $"Show activates Original ({host.Active?.Id})");
                return;
            }

            CheckHangar(ctx, host, presentation, shell, store);
            CheckRefit(ctx, shell, host.Features.Get<CareerFeature>());
            CheckBuilds(ctx, library, store, folder);
        }
        finally
        {
            PaintJobs.Current = previous;
            GraphicsMode.Set(wasEnhanced);
            host.Deactivate();
            Input.MouseMode = Input.MouseModeEnum.Visible;
            MenuSuiteHost.DropScratchPlanes(ctx, Suite);
        }
    }

    private static void CheckHangar(TestContext ctx, MenuHost host, OriginalPresentation presentation, OriginalShell shell, CustomPlaneStore store)
    {
        var hangar = host.Features.Get<HangarFeature>();
        shell.OpenHangarTab(OriginalScreen.HangarPaint, "Suite Painted");
        foreach (var (node, jobs) in new[] { (Uncovered, Array.Empty<string>()), ("player_fury", new[] { "Fury Only", "Suite Stripes" }), (Devastator, new[] { "Suite Stripes" }) })
        {
            hangar.PickAirframe(Airframe(node));
            if (hangar.DefaultsAsk != null)
            {
                hangar.AnswerDefaultsAsk(false);
            }

            ctx.Check(shell.Hangar!.OpenHangarDropdownOn(OriginalHangarScreen.PatternDropKey), $"{node}: the pattern list opens");
            int patterns = hangar.WearablePatterns().Count;
            var offered = HangarPaint.PaintPicks(hangar.Scratch, PaintJobs.Current).Select(p => HangarPaint.PaintLabel(hangar.Strings, p)).ToList();
            ctx.Check(offered.Skip(patterns).SequenceEqual(jobs) && shell.Rows.Any(r => r.Kind == OriginalRowKind.ListRow),
                $"{node}: after its {patterns} patterns the list offers '{string.Join("', '", offered.Skip(patterns))}'");
            shell.Step(new MenuCommands { Back = true });
        }

        // The list's last row is the job, reached and picked with the keyboard.
        host.Tick(Dt);
        ctx.Check(presentation.PlanePreview == null, $"under Original a pattern's plane draws its 2D art");
        shell.Hangar!.OpenHangarDropdownOn(OriginalHangarScreen.PatternDropKey);
        for (int i = 0; i < hangar.WearablePatterns().Count; i++)
        {
            shell.Step(new MenuCommands { MoveY = 1 });
        }

        shell.Step(new MenuCommands { Accept = true });
        ctx.Check(hangar.Scratch is { PaintJob: Striped, PaintPattern: CustomPlaneDef.StockPattern }, $"the last row picks the job over Fortune ({hangar.Scratch.PaintJob}, {hangar.Scratch.PaintPattern})");
        PaintJobs.Current.Prepare(Striped, Devastator).Wait();
        for (int i = 0; i < 4; i++)
        {
            host.Tick(Dt);
        }

        var stage = presentation.PlanePreview;
        ctx.Check(stage is { Warming: false, Shown: { Job: Striped, Node: Devastator }, Model: not null },
            $"the 3D preview shows the job under Original graphics ({stage?.Shown?.Node} in {stage?.Shown?.Job})");
        ctx.Check(hangar.Commit(), $"the plane saves ({hangar.Message})");
        ctx.Check(store.Load("Suite Painted")?.PaintJob == Striped, $"and reads back in the job ({store.Load("Suite Painted")?.PaintJob})");
    }

    private static void CheckRefit(TestContext ctx, OriginalShell shell, CareerFeature career)
    {
        bool posed = shell.Logbook?.Pose(CareerPoseAid.Aid + ":refit-paint-job") ?? false;
        var build = career.Current?.Planes[0].Build;
        ctx.Check(posed && build != null, $"the refit's paint sheet opens");
        if (!posed || build == null)
        {
            return;
        }

        string node = StockAirframes.Node(build.Airframe);
        ctx.Check(build.PaintJob == PaintJobs.Current.For(node)[^1], $"its list's last row puts {build.PaintJob} on the {node}");
        shell.Compose();
        ctx.Check(shell.Rows.Any(r => r.Key.StartsWith(CareerRefitPage.ItemKeyPrefix, StringComparison.Ordinal)), $"the list stands open on it");
    }

    private static void CheckBuilds(TestContext ctx, PatternLibrary library, CustomPlaneStore store, string folder)
    {
        using var textures = new TextureArchive(ctx.ChapterTextures("C1")!);
        var saved = store.Load("Suite Painted")!;
        PlaneBuilder Built(CustomPlaneDef def, out Node3D model)
        {
            var builder = new PlaneBuilder(ctx.Planes, textures, spinningProps: true, scheme: CustomPlaneBuild.PaintOn(def, Devastator), patterns: library);
            model = builder.Build(Devastator);
            return builder;
        }

        var models = new List<Node3D>();
        try
        {
            var worn = Built(saved, out var model);
            models.Add(model);
            ctx.Check(worn.Painter is { HasCopies: true } painter && painter.CopyFor(Wing, WingTop) is { } copy && copy.GetWidth() == 2 * library.Skin("FORTUNE", Wing)!.Width,
                $"the built plane wears the job's copy of {WingTop} at twice the skin's size");

            var fury = store.Load(saved.Name)!;
            (fury.Airframe, fury.PaintJob) = (Airframe("player_fury"), FuryOnly);
            var other = CustomPlaneBuild.PaintOn(fury, "player_fury");
            fury.PaintJob = Striped;
            ctx.Check(other.PaintJob == FuryOnly && other.ToString() != CustomPlaneBuild.PaintOn(fury, "player_fury").ToString(), $"two jobs in the same colours have keys of their own ({other})");

            PaintJobs.Current = PaintJobs.Open(folder + "-gone");
            var missing = store.Load(saved.Name)!;
            var bare = Built(missing, out model);
            models.Add(model);
            missing.PaintJob = null;
            var plain = Built(missing, out model);
            models.Add(model);
            ctx.Check(store.Load(saved.Name)!.PaintJob == Striped && bare.Painter is { HasCopies: false, PaintedSkins: > 0 },
                $"without the folder the save still names the job and {bare.Painter?.PaintedSkins} skins are painted");
            ctx.Check(Pixels(bare).SequenceEqual(Pixels(plain)) && !Pixels(bare).SequenceEqual(Pixels(worn)), $"in Fortune's own paint and the plane's three colours");
        }
        finally
        {
            models.ForEach(m => m.Free());
        }
    }

    private static int Airframe(string node) => StockAirframes.IdOf(node)!.Value;

    private static byte[] Pixels(PlaneBuilder builder) => builder.Painter!.Substitute(Wing, null)!.GetImage().GetData();

    // Diagonal yellow stripes at twice the skins' size on every aircraft but one. The top of the Devastator's left wing
    // has a surface copy of red and white squares. The second job paints the Fury alone, plain green.
    private static void WriteJobs(GameZ planes, PatternLibrary library, string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        var stripes = new PaintJob { Name = "Suite Stripes", Scale = 2, Colors = new[] { new byte[] { 30, 60, 110 }, new byte[] { 20, 20, 24 }, new byte[] { 230, 230, 230 } } };
        var green = new PaintJob { Name = "Fury Only", Scale = 1, Colors = stripes.Colors };
        foreach (string node in StockAirframes.Nodes.Where(n => n != Uncovered))
        {
            var plane = stripes.Planes[node] = new PaintJobPlane();
            foreach (string texture in PlaneSurfaces.For(planes, planes.FindByName(node)!).Textures)
            {
                string skin = PlanePainter.SkinNameFor(texture);
                if (library.Skin("FORTUNE", skin) is not { } bm || plane.Skins.ContainsKey(skin))
                {
                    continue;
                }

                var into = plane.Skins[skin] = new PaintJobSkin(bm.Width, bm.Height);
                into.Layers[PaintLayer.Paint] = Drawn(bm, 2, (x, y) => (x + y) / 16 % 4 == 0 ? Colors.Gold : null);
                if (node == Devastator && skin == Wing)
                {
                    into.Surfaces[WingTop] = new SortedDictionary<PaintLayer, PaintImage>
                    {
                        [PaintLayer.Paint] = Drawn(bm, 2, (x, y) => ((x / 32) + (y / 32)) % 2 == 0 ? Colors.Red : Colors.White),
                    };
                }

                if (node == "player_fury")
                {
                    var only = green.Planes.TryGetValue(node, out var had) ? had : green.Planes[node] = new PaintJobPlane();
                    (only.Skins[skin] = new PaintJobSkin(bm.Width, bm.Height)).Layers[PaintLayer.Paint] = Drawn(bm, 1, (_, _) => Colors.Green);
                }
            }
        }

        Directory.CreateDirectory(folder);
        PaintJobFile.Save(stripes, Path.Combine(folder, Striped));
        PaintJobFile.Save(green, Path.Combine(folder, FuryOnly + ".zip"));
    }

    private static PaintImage Drawn(PaintBitmap skin, int scale, Func<int, int, Color?> paint)
    {
        int width = skin.Width * scale, height = skin.Height * scale;
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            if (paint(i % width, i / width) is { } colour)
            {
                (rgba[i * 4], rgba[(i * 4) + 1], rgba[(i * 4) + 2], rgba[(i * 4) + 3]) = ((byte)colour.R8, (byte)colour.G8, (byte)colour.B8, 255);
            }
        }

        return PaintImage.Edited(width, height, rgba)!;
    }

    // The suite steps the shell itself, so its seat never has a frame.
    private sealed class SilentSeat : IMenuInputSource
    {
        public string DeviceLabel => "silent";

        public bool CapturingText { get; set; }

        public MenuCommands Poll(float dt) => MenuCommands.None;

        public void Prime()
        {
        }
    }
}
