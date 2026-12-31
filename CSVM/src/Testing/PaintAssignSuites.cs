using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>A paint job given to a faction in the painter, and flown by it: in the game's data and as a player's own repaint.
/// The suites make up the source checkout and the mods folders in the run's scratch, with a copy of the faction table.</summary>
internal static class PaintAssignSuites
{
    private const string Assigned = "paint-assign";
    private const string Flown = "career-faction-job";
    private const string Repainted = "net-coop-faction-repaint";
    private const string Job = "suite-stripes";
    private const string Faction = "british";

    // Both fly with the British on the rival nation's sortie. The job covers the first alone.
    private const string Covered = "player_balmoral";

    [Suite(Assigned,
        "the job list's Assign asks for a faction, ships the job into the checkout and names it in that faction's row alone, and the "
        + "dialog then opens on that faction. The faction page's pictures come out in the colours they are given as the plane itself does. "
        + "Without a checkout Assign makes the player's own job repaint the faction, the list names it, and Clear ends it, with the "
        + "game's data untouched. The list and the dialog fit 1024x768 in every language")]
    internal static void Assign(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.ChapterTextures("C1"), $"C1 textures");
        using var was = new Shipped(ctx, Assigned);
        string language = Lines.Language;
        var shipped = was.Checkout;
        string folder = PaintJobs.FolderIn(was.Root);
        PaintJobFile.Save(Stripes(ctx), Path.Combine(folder, Job));
        PaintJobs.Current = PaintJobs.Current.Reopen();
        PaintEditor? editor = null;
        PaintEditor Open(ShippedPaint? checkout)
        {
            editor?.Free();
            editor = new PaintEditor(ctx.Data, ctx.DataRoot, folder, Path.Combine(was.Root, "recovery"), null, null, () => { }, shipped: checkout);
            ctx.Host.AddChild(editor);
            editor.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
            editor.Size = new Vector2(1024, 768);
            return editor;
        }

        try
        {
            CheckOwn(ctx, Open(null), shipped);
            string[] before = File.ReadAllLines(shipped.FactionsFile);
            var open = Open(shipped);
            ctx.Check(open.Jobs.Assign is { Visible: true, Disabled: false } && open.Jobs.Picked == Job, $"Assign waits on {open.Jobs.Picked}");
            open.Jobs.Assign.EmitSignal(BaseButton.SignalName.Pressed);
            ctx.Check(Choices(open)[0] is { ItemCount: 2, Selected: 0 }, $"a checkout offers the player's mods first, then the game's data");
            var list = InGameData(open);
            var factions = Factions.Load(shipped.FactionsFile).All;
            ctx.Check(list.ItemCount == factions.Count && list.Selected == 0, $"it offers the {list.ItemCount} factions");
            list.Selected = factions.ToList().FindIndex(f => f.Id == Faction);
            open.Dialog!.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
            ctx.Check(open.Jobs.Assign.Disabled, $"the list holds while the files are written");
            for (int i = 0; i < 2000 && open.Jobs.Assign.Disabled; i++)
            {
                Thread.Sleep(5);
                open.Step(0);
            }

            string[] after = File.ReadAllLines(shipped.FactionsFile);
            ctx.Check(after.Length == before.Length + 1 && before.Except(after).Count() == 1, $"the {Faction} row alone has changed, by one line ({open.Messages.Text})");
            ctx.Check(Factions.Shipped.Of(Faction)!.Paint!.Pattern == Job && PaintJobs.Shipped.Jobs.ContainsKey(Job), $"the running game has the job and the {Faction} wear it");
            ctx.Check(ShippedPaintCheck.Faults(Path.Combine(shipped.Jobs, Job)) is { Count: 0 }, $"the shipped job passes the commit's check");
            CheckPictures(ctx, shipped);

            open.Jobs.Assign.EmitSignal(BaseButton.SignalName.Pressed);
            ctx.Check(factions[InGameData(open).Selected].Id == Faction && ClearButton(open).Disabled && PaintJobs.Current.Repaints.Count == 0,
                $"asked again, the dialog opens on the {Faction}, with no Clear for the game's data, and the player's own job repaints nobody");
            foreach (string each in new[] { "en", "de", "ja" })
            {
                Lines.Use(each);
                open = Open(shipped);
                var needs = open.GetCombinedMinimumSize();
                var row = open.Jobs.Assign.GetParent<Control>().GetCombinedMinimumSize();
                open.Jobs.Assign.EmitSignal(BaseButton.SignalName.Pressed);
                ctx.Check(needs.X <= 1024 && needs.Y <= 768 && row.X <= 1024 && open.Dialog!.Size is { X: <= 1024, Y: <= 736 },
                    $"the list and the dialog fit 1024x768 in {each} ({needs}, buttons {row.X:0}, {open.Dialog!.Size})");
            }
        }
        finally
        {
            editor?.Free();
            Lines.Use(language);
        }
    }

    [Suite(Flown,
        "the British of career-rival-nation wear a shipped job of stripes that covers one of their airframes. Every enemy but an ace "
        + "flies it on that airframe and Fortune's skins in the faction's colours on the others")]
    internal static void FactionJob(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez("C3"), $"C3's world");
        using var was = new Shipped(ctx, Flown);
        was.Checkout.Assign(Job, Stripes(ctx), Faction, was.Library.Skin);
        Factions.Shipped = Factions.Load(was.Checkout.FactionsFile);

        // The game's own data, as an installed game reads it. Its text folders are no paint jobs.
        ctx.Same(3, PaintJobs.OpenShipped(folder: "res://data/text").Skipped.Count, $"the folders of the game's data are found and checked");
        ctx.Check(PaintJobs.ReaderOf("res://data")("career_factions.json", 12) is { Length: 12 } && PaintJobs.ReaderOf("res://data")("none", 12) == null, $"and their files read no further than asked");
        PaintJobs.Shipped = PaintJobs.OpenShipped(was.Library.Skin, was.Checkout.Jobs);
        CareerSuites.FlyRivalNation(ctx, (c, _, career, _) =>
        {
            var worn = career.Opposition.Enemies.Where(e => !e.Flight.Ace && e.Flight.Faction == null)
                .Select(e => (Node: StockAirframes.Node(e.Flight.Airframe), e.Aircraft.Presentation.Scheme)).ToList();
            int striped = worn.Count(w => w.Scheme?.PaintJob == PaintJobs.ShippedPrefix + Job), plain = worn.Count(w => w.Scheme is { PaintJob: null, WhereMissing: "fortune" });
            c.Check(worn.All(w => w.Scheme?.PaintJob != null == (w.Node == Covered)) && striped > 0 && plain > 0 && striped + plain == worn.Count,
                $"{striped} of {worn.Count} enemies wear the job and {plain} Fortune ({string.Join(", ", worn.Select(w => $"{w.Node}: {w.Scheme?.PaintJob ?? w.Scheme?.WhereMissing}"))})");
            c.Check(worn.All(w => w.Scheme!.Color1.R8 == 210), $"all in the job's colours");
        });
    }

    [Suite(Repainted,
        "the British of career-rival-nation flown as a co-op career over a loopback, the host's mods folder repainting them in red "
        + "stripes and the guest's in green. Each machine sees its own job and colours on the one airframe the job covers, and the British's "
        + "own paint on the others. The two sorties are the same")]
    internal static void EachItsOwnRepaint(TestContext ctx)
    {
        using var was = new Shipped(ctx, Repainted);
        PaintJobs Mods(string id, byte[] colour)
        {
            string folder = PaintJobs.FolderIn(Path.Combine(was.Root, id));
            var job = Stripes(ctx);
            job.Colors[0] = colour;
            PaintJobFile.Save(job, Path.Combine(folder, id));
            new PaintJobStore(folder).Repaint(id, Faction);
            return PaintJobs.Open(folder, was.Library.Skin);
        }

        var theirs = Mods("green", new byte[] { 40, 180, 60 });
        PaintJobs.Current = Mods("red", new byte[] { 210, 60, 40 });
        NetCoopCareerSuites.FlyRivalNation(ctx, () => PaintJobs.Current = theirs, (host, guest) =>
        {
            foreach (var (career, job, red) in new[] { (host, "red", 210), (guest, "green", 40) })
            {
                var seen = career.Opposition.Enemies.Where(e => !e.Flight.Ace && e.Flight.Faction == null)
                    .Select(e => (Node: StockAirframes.Node(e.Flight.Airframe), e.Aircraft.Presentation.Scheme)).ToList();
                var striped = seen.Where(s => s.Node == Covered).ToList();
                var plain = seen.Where(s => s.Node != Covered).ToList();
                ctx.Check(striped.Count > 0 && striped.All(s => s.Scheme?.PaintJob == job && s.Scheme.Color1.R8 == red),
                    $"{striped.Count} {Covered} wear {job} in its colours ({string.Join(", ", striped.Select(s => s.Scheme?.PaintJob ?? s.Scheme?.Pattern))})");
                ctx.Check(plain.Count > 0 && plain.All(s => s.Scheme is { PaintJob: null } p && string.Equals(p.Pattern, "british", StringComparison.OrdinalIgnoreCase)),
                    $"and {plain.Count} others the British's own ({string.Join(", ", plain.Select(s => $"{s.Node}: {s.Scheme?.PaintJob ?? s.Scheme?.Pattern}"))})");
            }
        });
    }

    // The same editor in an installed game: the player's own job changes, the faction table and the shipped jobs do not.
    private static void CheckOwn(TestContext ctx, PaintEditor editor, ShippedPaint shipped)
    {
        byte[] table = File.ReadAllBytes(shipped.FactionsFile);
        var paint = Factions.Shipped.Of(Faction)!.Paint;
        editor.Jobs.Assign.EmitSignal(BaseButton.SignalName.Pressed);
        var list = Choices(editor).Single();
        ctx.Check(list.Selected == 0 && ClearButton(editor).Disabled, $"an installed game asks for the faction alone, with nothing to clear yet");
        Pick(list, Factions.Shipped.All.ToList().FindIndex(f => f.Id == Faction));
        editor.Dialog!.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
        string name = Factions.NameOf(Faction), row = editor.Jobs.Rows.Single();
        ctx.Check(PaintJobs.Current.Repaints.GetValueOrDefault(Faction) == Job && row.Contains($"[{name}]", StringComparison.Ordinal),
            $"the player's job repaints the {Faction}, and the list says so ({row}{editor.Messages.Text})");
        ctx.Check(Factions.Shipped.PaintOf(Faction, Covered)?.Scheme(Covered, _ => null).PaintJob == Job && Factions.Shipped.Of(Faction)!.Paint == paint
            && File.ReadAllBytes(shipped.FactionsFile).AsSpan().SequenceEqual(table) && !Directory.EnumerateFileSystemEntries(shipped.Jobs).Any(),
            $"the next sortie flies it, and the game's data is as it was");

        editor.Jobs.Assign.EmitSignal(BaseButton.SignalName.Pressed);
        ctx.Check(Factions.Shipped.All[Choices(editor).Single().Selected].Id == Faction && !ClearButton(editor).Disabled, $"asked again, the dialog opens on it with Clear live");
        ClearButton(editor).EmitSignal(BaseButton.SignalName.Pressed);
        row = editor.Jobs.Rows.Single();
        ctx.Check(editor.Dialog == null && PaintJobs.Current.Repaints.Count == 0 && !row.Contains('[', StringComparison.Ordinal), $"Clear ends it ({row})");
    }

    // The four pictures laid over one another in three colours, against the plane drawn in those colours.
    private static void CheckPictures(TestContext ctx, ShippedPaint shipped)
    {
        string folder = Path.Combine(shipped.Pictures, Job);
        if (DisplayServer.GetName() == SuiteRender.Headless)
        {
            ctx.Note($"headless draws no pictures");
            return;
        }

        var files = Enumerable.Range(0, 4).Select(n => Path.Combine(folder, $"{Covered}_{n}.png")).ToList();
        ctx.Check(files.All(File.Exists) && Directory.GetFiles(folder).Length == 4, $"four pictures of the one plane the job covers");
        if (!files.All(File.Exists))
        {
            return;
        }

        var plates = files.Select(f => PngImage.Decode(File.ReadAllBytes(f))!.Rgba).ToList();
        int[][] colours = { new[] { 210, 60, 40 }, new[] { 30, 80, 190 }, new[] { 240, 220, 120 } };
        using var pictures = new Pictures(ctx, new PaintPagePictures(ctx.Data, ctx.DataRoot, Job, folder + "-direct"));
        byte[] direct = pictures.Of.Shot(Covered, colours)!;
        double off = 0;
        int shown = 0, worst = 0;
        byte[] made = new byte[direct.Length];
        for (int i = 0; i < direct.Length; i += 4)
        {
            double alpha = 0;
            for (int c = 0; c < 3; c++)
            {
                double got = 0;
                alpha = 0;
                foreach (int n in new[] { 1, 2, 3, 0 })
                {
                    double a = plates[n][i + 3] / 255.0;
                    got = (got * (1 - a)) + ((n == 0 ? plates[0][i + c] : colours[n - 1][c]) * a);
                    alpha += (1 - alpha) * a;
                }

                made[i + c] = (byte)got;
                int apart = (int)Math.Abs(got - direct[i + c]);
                off += direct[i + 3] == 0 ? 0 : apart;
                worst = Math.Max(worst, apart);
            }

            made[i + 3] = (byte)(alpha * 255);
            shown += direct[i + 3] == 0 ? 0 : 3;
        }

        File.WriteAllBytes(Path.Combine(folder, "..", "composite.png"), PngWriter.EncodeRgba(PaintPagePictures.Wide, PaintPagePictures.High, made));
        File.WriteAllBytes(Path.Combine(folder, "..", "direct.png"), PngWriter.EncodeRgba(PaintPagePictures.Wide, PaintPagePictures.High, direct));
        ctx.Note($"the page's picture is off by {off / Math.Max(1, shown):0.00} on average, {worst} at worst");
        ctx.Check(shown > 60000 && off / shown < 3, $"in three other colours they give the plane to within {off / Math.Max(1, shown):0.0} of 255 on average, {worst} at worst, over {shown / 3} texels");
    }

    private static List<OptionButton> Choices(PaintEditor editor) =>
        editor.Dialog!.FindChildren("*", nameof(OptionButton), recursive: true, owned: false).OfType<OptionButton>().ToList();

    private static Button ClearButton(PaintEditor editor) =>
        editor.Dialog!.FindChildren("*", nameof(Button), recursive: true, owned: false).OfType<Button>().Single(b => b.Text == Lines.Text("paint.clear"));

    // A choice made in code raises nothing, so the signal a click sends goes with it.
    private static void Pick(OptionButton list, int at)
    {
        list.Selected = at;
        list.EmitSignal(OptionButton.SignalName.ItemSelected, at);
    }

    // The faction list, with the game's own data picked over the player's mods.
    private static OptionButton InGameData(PaintEditor editor)
    {
        Pick(Choices(editor)[0], 1);
        return Choices(editor)[1];
    }

    // Diagonal stripes on each skin of the one plane.
    private static PaintJob Stripes(TestContext ctx)
    {
        using var textures = new TextureArchive(ctx.ChapterTextures("C1")!);
        var job = new PaintJob { Name = "Suite Stripes", Scale = 1, Colors = new[] { new byte[] { 210, 60, 40 }, new byte[] { 30, 80, 190 }, new byte[] { 240, 220, 120 } } };
        var part = job.Planes[Covered] = new PaintJobPlane();
        foreach (string skin in PlaneSurfaces.For(ctx.Planes, ctx.Planes.FindByName(Covered)!).Textures.Where(t => textures.Lookup(t) != null).Select(PlanePainter.SkinNameFor).Distinct())
        {
            var size = textures.Lookup(skin) ?? textures.Lookup(skin.TrimEnd('1'));
            if (size == null)
            {
                continue;
            }

            byte[] rgba = new byte[size.Width * size.Height * 4];
            for (int i = 0; i < size.Width * size.Height; i++)
            {
                if (((i % size.Width) + (i / size.Width)) / 16 % 4 == 0)
                {
                    (rgba[i * 4], rgba[(i * 4) + 1], rgba[(i * 4) + 2], rgba[(i * 4) + 3]) = (20, 160, 70, 255);
                }
            }

            part.Skins[skin] = new PaintJobSkin(size.Width, size.Height);
            part.Skins[skin].Layers[PaintLayer.Paint] = PaintImage.Edited(size.Width, size.Height, rgba)!;
        }

        return job;
    }

    private sealed class Pictures : IDisposable
    {
        public Pictures(TestContext ctx, PaintPagePictures of)
        {
            Of = of;
            ctx.Host.AddChild(of);
        }

        public PaintPagePictures Of { get; }

        public void Dispose() => Of.Free();
    }

    // The made-up checkout, with the game's own lists back at the end.
    private sealed class Shipped : IDisposable
    {
        private readonly (PaintJobs Current, PaintJobs Shipped, Factions Factions) _was = (PaintJobs.Current, PaintJobs.Shipped, Factions.Shipped);

        public Shipped(TestContext ctx, string suite)
        {
            Root = Path.Combine(ctx.ScratchDir, suite);
            GameFileCopy.TryDelete(Root);
            Checkout = new ShippedPaint(Root);
            Directory.CreateDirectory(Checkout.Jobs);
            // Through res://, since an export has no checkout to copy it from.
            File.WriteAllBytes(Checkout.FactionsFile, Godot.FileAccess.GetFileAsBytes(Factions.DefaultPath));
            Library = PatternLibrary.Load(RofFiles.For(ctx.DataRoot));
            PaintJobs.Current = PaintJobs.Open(PaintJobs.FolderIn(Root), Library.Skin);
            PaintJobs.Shipped = PaintJobs.OpenShipped(Library.Skin, Checkout.Jobs);
            Factions.Shipped = Factions.Load(Checkout.FactionsFile);
        }

        public string Root { get; }

        public ShippedPaint Checkout { get; }

        public PatternLibrary Library { get; }

        public void Dispose() => (PaintJobs.Current, PaintJobs.Shipped, Factions.Shipped) = _was;
    }
}
