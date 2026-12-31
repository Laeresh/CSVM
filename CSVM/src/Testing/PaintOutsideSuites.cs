using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.UI.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The paint editor beside another paint program. The suite plays that program: it rewrites the files the editor
/// hands out. They go to the system's temp folder, since none enters a git working tree, and no folder is opened.</summary>
internal static class PaintOutsideSuites
{
    private const string Suite = "paint-outside";
    private const string Wing = "dev_wing";
    private const float Dt = 1f / 60f;

    [Suite(Suite,
        "the paint editor's Edit Outside button writes a skin's layers at 4x and opens their folder. A save of another program shows "
        + "in the document, on the plane and as one undo step, its delay logged. A save during a stroke waits for its end, and one of another "
        + "size is refused and shown. A save waits for its plane, is in the saved job, and is asked about where the job cannot hold "
        + "it. Closing deletes the files. The editor fits 1024x768 and 1280x720 with the button in every language")]
    internal static void Outside(TestContext ctx) => PaintToolSuites.Open(ctx, Suite, 4, hand =>
    {
        string root = Path.Combine(Path.GetTempPath(), $"csvm-paint-outside-{System.Environment.ProcessId}"), language = Lines.Language;
        GameFileCopy.TryDelete(root);
        var player = new Painter(hand, root);
        try
        {
            CheckSave(ctx, player);
            CheckMeeting(ctx, player);
            CheckRefusal(ctx, player);
            CheckOtherPlane(ctx, player);
            CheckSizes(ctx, player);
            CheckEnd(ctx, player);
        }
        finally
        {
            Lines.Use(language);
            hand.Editor.Bench.Outside.Forget();
            hand.Editor.Bench.Outside.Close();
            GameFileCopy.TryDelete(root);
        }
    });

    private static void CheckSave(TestContext ctx, Painter player)
    {
        var (hand, bench) = (player.Hand, player.Bench);
        bench.Layers.Surface.Switch.ButtonPressed = true;
        hand.Editor.Step(Dt);
        string folder = player.HandOut();
        ctx.Check(player.Opened.Count == 1 && Directory.GetFiles(folder).Length == 3, $"the button writes three files and opens their folder ({hand.Editor.Messages.Text})");
        ctx.Check(Path.GetFileName(folder) == Wing && !hand.Document.CanUndo, $"named after the skin, and the job is as it was ({Path.GetFileName(folder)})");

        var target = bench.Texture.Target!.Value;
        var times = new List<double>();
        foreach (var layer in new[] { PaintLayer.Paint, PaintLayer.Zones, PaintLayer.Shading, PaintLayer.Paint })
        {
            byte[] was = player.Read(folder, layer, out int width);
            byte ink = (byte)(40 + (times.Count * 50));
            Box(was, width, 100, 100, 200, 150, ink, layer == PaintLayer.Zones ? (byte)(255 - ink) : ink, layer == PaintLayer.Zones ? (byte)0 : ink);
            player.Write(folder, layer, was, width);
            long at = Stopwatch.GetTimestamp();
            bool came = player.Wait(() => hand.Document.CanUndo);
            times.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds);
            var pick = hand.At(200, 170);
            ctx.Check(came && layer switch
            {
                PaintLayer.Paint => pick.Paint == (ink, ink, ink, 255),
                PaintLayer.Zones => pick.Zones == (ink, 255 - ink, 0),
                _ => pick.Shading == (ink, ink, ink),
            }, $"a save of the {layer} file is in the document ({pick})");
            hand.CheckShown(ctx, $"after a save of the {layer} file");
            var (r, g, b) = player.OnPlane(target, 200, 170);
            var (wr, wg, wb) = pick.Finished;
            ctx.Check((r, g, b) == (wr, wg, wb), $"and on the plane's own texture ({r},{g},{b})");
            hand.Key(Key.Z, ctrl: true);
            ctx.Check(!hand.Document.CanUndo, $"and one undo takes it back");
            player.Wait(() => false, 0.6);
            ctx.Check(!hand.Document.CanUndo, $"which the next look leaves so");
        }

        ctx.Note($"a save of a 4x skin shows after {string.Join(", ", times.Select(t => $"{t:0}"))} ms");
    }

    private static void CheckMeeting(TestContext ctx, Painter player)
    {
        var hand = player.Hand;
        string folder = player.HandOut();
        hand.Bench.Pen.Colour = (10, 200, 90);
        hand.Bench.Pen.Ink = PaintInk.Paint;
        hand.Bench.Pen.Size = 20;
        hand.Press(new Vector2(150f, 130f));
        hand.Move(new Vector2(180f, 130f));
        byte[] file = player.Read(folder, PaintLayer.Paint, out int width);
        Box(file, width, 400, 100, 60, 60, 1, 2, 250);
        player.Write(folder, PaintLayer.Paint, file, width);
        player.Wait(() => false, 1);
        ctx.Check(hand.At(430, 130).Paint != (1, 2, 250, 255), $"a save waits while the mouse holds a stroke");
        hand.Release(new Vector2(180f, 130f));
        player.Wait(() => hand.At(430, 130).Paint == (1, 2, 250, 255));
        ctx.Check(hand.At(430, 130).Paint == (1, 2, 250, 255) && hand.At(165, 130).Paint == (10, 200, 90, 255), $"then both are there ({hand.At(430, 130).Paint}, {hand.At(165, 130).Paint})");
        hand.Key(Key.Z, ctrl: true);
        ctx.Check(hand.At(430, 130).Paint != (1, 2, 250, 255) && hand.At(165, 130).Paint == (10, 200, 90, 255), $"as two steps");
        hand.Key(Key.Z, ctrl: true);
    }

    private static void CheckRefusal(TestContext ctx, Painter player)
    {
        var hand = player.Hand;
        string folder = player.Opened[^1];
        string before = player.Look();
        player.Write(folder, PaintLayer.Paint, new byte[64 * 32 * 4], 64);
        player.Wait(() => hand.Editor.Messages.Visible && hand.Editor.Messages.Text.Contains("64x32"));
        ctx.Check(hand.Editor.Messages.Text.Contains("64x32") && hand.Editor.Messages.Text.Contains($"{hand.Document.Finished(hand.Bench.Texture.Target!.Value).Width}x"), $"another size is refused ({hand.Editor.Messages.Text})");
        File.WriteAllText(player.At(folder, PaintLayer.Shading), "no picture");
        player.Wait(() => hand.Editor.Messages.Text.Contains("(surface)"), 6);
        ctx.Check(hand.Editor.Messages.Text.Contains("(surface)") && player.Look() == before, $"and so is a file that is no PNG ({hand.Editor.Messages.Text}), and the layers stay");
    }

    private static void CheckOtherPlane(TestContext ctx, Painter player)
    {
        var hand = player.Hand;
        string folder = player.Opened[0];
        var session = hand.Editor.Session!;
        string plane = session.Plane!;
        Press(hand.Editor, Lines.Text("paint.add_plane"));
        hand.Editor.Dialog!.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
        string other = session.Plane!;
        byte[] file = player.Read(folder, PaintLayer.Paint, out int width);
        Box(file, width, 300, 200, 60, 60, 1, 250, 2);
        player.Write(folder, PaintLayer.Paint, file, width);
        player.Wait(() => false, 1);
        ctx.Check(!hand.Document.CanUndo && session.Plane == other && other != plane, $"a save for a plane that is not open waits");
        player.Show(plane);
        hand.Bench.Skins.Pick(Wing);
        player.Wait(() => hand.Document.CanUndo);
        ctx.Check(hand.Document.Pick(new PaintTarget(Wing), 330, 230)!.Value.Paint == (1, 250, 2, 255), $"and is there once that plane shows again");

        Box(file, width, 500, 200, 60, 60, 250, 1, 2);
        player.Write(folder, PaintLayer.Paint, file, width);
        ctx.Check(hand.Editor.Save() && hand.Document.Pick(new PaintTarget(Wing), 530, 230)!.Value.Paint == (250, 1, 2, 255) && !session.Unsaved, $"a save of the job takes in what was saved outside just before");
    }

    private static void CheckEnd(TestContext ctx, Painter player)
    {
        var (editor, hand) = (player.Hand.Editor, player.Hand);
        string root = hand.Bench.Outside.Root;
        editor.Leave();
        ctx.Check(editor.Dialog != null && editor.Session != null, $"leaving asks about the two refused files ({editor.Dialog?.DialogText})");
        int opened = player.Opened.Count;
        editor.Dialog?.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
        ctx.Check(player.Opened.Count == opened + 1 && editor.Session != null, $"Open shows their folder and the job stays open");

        // Saved for a plane the editor does not show, and the job is left at once.
        player.Show(player.Bench.Session!.Job.Planes.Keys.First(p => p != player.Bench.Session.Plane));
        byte[] file = player.Read(player.Opened[0], PaintLayer.Paint, out int width);
        Box(file, width, 600, 200, 60, 60, 9, 8, 7);
        player.Write(player.Opened[0], PaintLayer.Paint, file, width);
        editor.Leave();
        ctx.Check(hand.Document.Pick(new PaintTarget(Wing), 630, 230)?.Paint == (9, 8, 7, 255), $"leaving opens the plane that has a save waiting and takes it");
        Press(editor.Dialog!, Lines.Text("paint.discard"));
        ctx.Check(editor.Dialog != null && editor.Session is { Unsaved: true }, $"Discard goes on to the question about the job ({editor.Dialog?.DialogText})");
        Press(editor.Dialog!, Lines.Text("paint.discard"));

        // What leaving does to the window in the game.
        editor.GetParent().RemoveChild(editor);
        ctx.Check(Directory.GetFileSystemEntries(root).Length == 0, $"and the folders are gone with the window ({Directory.GetFileSystemEntries(root).Length} left)");
    }

    private static void CheckSizes(TestContext ctx, Painter player)
    {
        var editor = player.Hand.Editor;
        string folder = PaintJobs.Current.Folder!, id = PaintJobs.Current.Jobs.Keys.First();
        foreach (string language in new[] { "en", "de", "ja" })
        {
            Lines.Use(language);
            var fresh = new PaintEditor(ctx.Data, ctx.DataRoot, folder, Path.Combine(ctx.ScratchDir, Suite, "recovery-" + language), null, id, () => { });
            editor.GetParent().AddChild(fresh);
            fresh.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
            foreach (bool flat in new[] { false, true })
            {
                fresh.Bench.Layers.Texture.ButtonPressed = flat;
                foreach (var size in new[] { new Vector2(1024, 768), new Vector2(1280, 720) })
                {
                    fresh.Size = size;
                    fresh.Step(Dt);
                    var needs = fresh.Bench.GetParent().GetParent<Control>().GetCombinedMinimumSize();
                    ctx.Check(needs.X <= size.X && needs.Y <= size.Y, $"the editor fits {size.X:0}x{size.Y:0} in {language}, texture view {flat} (needs {needs.X:0}x{needs.Y:0})");
                }
            }

            fresh.GetParent().RemoveChild(fresh);
            fresh.QueueFree();
        }
    }

    private static void Box(byte[] rgba, int width, int x, int y, int w, int h, byte r, byte g, byte b)
    {
        for (int i = 0; i < w * h; i++)
        {
            new[] { r, g, b, (byte)255 }.CopyTo(rgba, (((y + (i / w)) * width) + x + (i % w)) * 4);
        }
    }

    private static void Press(Node under, string label) =>
        under.FindChildren("*", nameof(Button), recursive: true, owned: false).OfType<Button>().First(b => b.Text == label).EmitSignal(BaseButton.SignalName.Pressed);

    // The player at the editor, with another paint program open beside it.
    private sealed class Painter
    {
        public Painter(PaintToolSuites.Hand hand, string root)
        {
            Hand = hand;
            Bench.Outside.Root = root;
            Bench.Outside.Opener = (folder, _) =>
            {
                Opened.Add(folder);
                return default;
            };
        }

        public PaintToolSuites.Hand Hand { get; }

        public PaintWorkbench Bench => Hand.Bench;

        public List<string> Opened { get; } = new();

        public string HandOut()
        {
            int before = Opened.Count;
            Hand.Editor.Step(Dt);
            Bench.Layers.Surface.Outside.EmitSignal(BaseButton.SignalName.Pressed);
            return Wait(() => Opened.Count > before, 20) ? Opened[^1] : throw new InvalidOperationException($"no folder: {Hand.Editor.Messages.Text}");
        }

        // Real time, since the files are looked at on another thread.
        public bool Wait(Func<bool> done, double seconds = 10)
        {
            for (long at = Stopwatch.GetTimestamp(), last = at; Stopwatch.GetElapsedTime(at).TotalSeconds < seconds;)
            {
                long now = Stopwatch.GetTimestamp();
                Hand.Editor.Step((float)Stopwatch.GetElapsedTime(last, now).TotalSeconds);
                last = now;
                if (done())
                {
                    return true;
                }

                Thread.Sleep(5);
            }

            return done();
        }

        public void Show(string plane)
        {
            var planes = Hand.Editor.FindChildren("*", nameof(OptionButton), recursive: true, owned: false).OfType<OptionButton>()
                .Select(b => (List: b, At: Enumerable.Range(0, b.ItemCount).FirstOrDefault(i => b.GetItemMetadata(i).AsString() == plane, -1))).First(b => b.At >= 0);
            planes.List.Select(planes.At);
            planes.List.EmitSignal(OptionButton.SignalName.ItemSelected, planes.At);
            _ = Bench.Plane.Faces;
            Hand.Editor.Step(Dt);
        }

        public string At(string folder, PaintLayer layer) => Directory.GetFiles(folder, "*" + PaintExport.EndingOf(layer)).Single();

        public byte[] Read(string folder, PaintLayer layer, out int width)
        {
            var image = PngImage.DecodeAny(File.ReadAllBytes(At(folder, layer)))!;
            width = image.Width;
            return image.Rgba;
        }

        public void Write(string folder, PaintLayer layer, byte[] rgba, int width) =>
            File.WriteAllBytes(At(folder, layer), PngWriter.EncodeRgba(width, rgba.Length / 4 / width, rgba));

        public string Look() => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Hand.Document.Finished(new PaintTarget(Wing)).ToBytes()));

        public (byte R, byte G, byte B) OnPlane(PaintTarget target, int x, int y)
        {
            using var image = TextureUpload.ReadBack(Bench.Plane.Stage!.Builder!.Painter!.Substitute(target.Skin, null)!);
            var at = image.GetData().AsSpan(((y * image.GetWidth()) + x) * 4, 3);
            return (at[0], at[1], at[2]);
        }
    }
}
