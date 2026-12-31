using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Mech3.Paint;
using CSVM.UI.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The paint editor's tools on the flat view and its colour pickers, driven by mouse and key events. The job lies
/// in the run's scratch.</summary>
internal static class PaintToolSuites
{
    private const string Suite = "paint-tools";
    private const string Devastator = "player_pfighter";
    private const string Wing = "dev_wing";
    private const float Dt = 1f / 60f;

    [Suite(Suite,
        "each tool of the paint editor's flat view, driven by input events: brush, eraser, line, rectangle, ellipse, fill with "
        + "its margin, colour picker, undo and redo. The texture shown equals a whole rebuild with its mipmaps in all four views. "
        + "A stroke stays one step past the view's edge, on lost focus and over a save, and the keys of a text field stay with it")]
    internal static void Tools(TestContext ctx) => Open(ctx, Suite, 4, hand =>
    {
        // The shared skin takes paint everywhere, a surface only on its own texels.
        hand.Bench.Layers.Surface.Switch.ButtonPressed = true;
        hand.Editor.Step(Dt);
        CheckFraming(ctx, hand);
        CheckBrush(ctx, hand);
        CheckShapes(ctx, hand);
        CheckFill(ctx, hand);
        CheckViews(ctx, hand);
        CheckOneStep(ctx, hand);
        CheckKeys(ctx, hand);
        CheckFull(ctx, hand);

        // The window closes in the middle of a stroke.
        hand.Press(new Vector2(300f, 200f));
        hand.Move(new Vector2(340f, 200f));
    });

    [Suite("paint-hex",
        "a hex colour typed or pasted into the field of the paint editor's pickers becomes the job's or the free paint's colour, "
        + "with Enter or when the picker closes. Text that is no colour changes nothing, and the field's keys reach no tool")]
    internal static void Hex(TestContext ctx) => Open(ctx, "paint-hex", 1, hand =>
    {
        hand.Bench.Layers.Surface.Switch.ButtonPressed = true;
        hand.Drag(new Vector2(30f, 30f), new Vector2(40f, 30f));
        CheckHex(ctx, hand);
    });

    [Suite("paint-upload",
        "a painted skin's texture takes a changed area of its bitmap: the renderer then holds a whole tint's bytes with Godot's "
        + "mipmaps, on a new texture and on a finished cutout handed over, whose alpha stays")]
    internal static void Upload(TestContext ctx)
    {
        const int W = 96, H = 64;
        var random = new Random(5);
        var bm = new PaintBitmap { Width = W, Height = H, Shading = new byte[W * H * 3], Slot1 = new byte[W * H], Slot2 = new byte[W * H], Slot3 = new byte[W * H] };
        random.NextBytes(bm.Shading);
        random.NextBytes(bm.Slot1);
        byte[][] colours = { new byte[] { 200, 10, 60 }, new byte[3], new byte[3] };
        Image Whole()
        {
            var image = Image.CreateFromData(W, H, false, Image.Format.Rgba8, PlanePainter.Tinted(bm, colours));
            image.GenerateMipmaps();
            return image;
        }

        // A cutout as a pack can ship one, finished from the same bitmap.
        Image Cut()
        {
            var image = Whole();
            image.ClearMipmaps();
            for (int i = 0; i < W * H; i += 3)
            {
                image.SetPixel(i % W, i / W, new Color(image.GetPixel(i % W, i / W), 0f));
            }

            image.GenerateMipmaps();
            return image;
        }

        var worn = TextureUpload.Create(Whole());
        foreach (var (picture, whole) in new (PaintPicture, Func<Image>)[] { (new PaintPicture(bm, colours), Whole), (new PaintPicture(Cut(), worn), Cut) })
        {
            foreach (var area in new[] { new PaintArea(13, 7, 30, 41), new PaintArea(95, 63, 1, 1), new PaintArea(-5, 50, 40, 40) })
            {
                for (int y = Math.Max(area.Y, 0); y < Math.Min(area.Bottom, H); y++)
                {
                    for (int x = Math.Max(area.X, 0); x < Math.Min(area.Right, W); x++)
                    {
                        bm.Slot1[bm.At(x, y)] = (byte)random.Next(256);
                    }
                }

                picture.Update(bm, colours, area);
            }

            using var shown = TextureUpload.ReadBack(picture.Texture);
            using var want = whole();
            ctx.Check(shown.GetData().AsSpan().SequenceEqual(want.GetData()), $"the renderer holds the changed texels and their mipmaps ({(picture.Texture == worn ? "a texture handed over" : "a new texture")})");
        }
    }

    /// <summary>Runs a check in an editor with a job of one plain Devastator open.</summary>
    /// <param name="flat">Whether to turn the flat view on, as a player would. Off leaves it as the editor opens.</param>
    internal static void Open(TestContext ctx, string suite, int scale, Action<Hand> check, OptionsStore? options = null, bool flat = true)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.ChapterTextures("C1"), $"C1 textures");
        var library = PatternLibrary.Load(RofFiles.For(ctx.DataRoot));
        string root = Path.Combine(ctx.ScratchDir, suite), folder = PaintJobs.FolderIn(root);
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(folder);
        var job = new PaintJob { Name = "Tools", Scale = scale, Colors = new[] { new byte[] { 200, 40, 30 }, new byte[] { 30, 60, 160 }, new byte[] { 230, 230, 220 } } };
        job.Planes[Devastator] = new PaintJobPlane { Base = "FORTUNE" };
        string id = new PaintJobStore(folder).Add(job);
        var previous = PaintJobs.Current;
        PaintEditor? editor = null;
        try
        {
            PaintJobs.Current = PaintJobs.Open(folder, library.Skin);
            editor = new PaintEditor(ctx.Data, ctx.DataRoot, folder, Path.Combine(root, "recovery"), null, id, () => { }, options);
            ctx.Host.AddChild(editor);
            if (flat)
            {
                editor.Bench.Layers.Texture.ButtonPressed = true;
            }

            check(new Hand(ctx, editor, scale));
        }
        finally
        {
            editor?.GetParent()?.RemoveChild(editor);
            editor?.QueueFree();
            PaintJobs.Current = previous;
        }
    }

    private static void CheckFraming(TestContext ctx, Hand hand)
    {
        var view = hand.Bench.Texture;
        ctx.Check(hand.Bench.Plane.Faces != null && view.Outline.Length > 100, $"the wing has an outline ({view.Outline.Length / 2} lines)");
        var at = new Vector2(250f, 180f);
        var texel = view.Framing.ToTexel(at);
        float fitted = view.Framing.Zoom;
        hand.Send(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = at });
        ctx.Check(view.Framing.Zoom > fitted && view.Framing.ToTexel(at).DistanceTo(texel) < 0.01f, $"the wheel zooms about the mouse ({fitted:0.00} to {view.Framing.Zoom:0.00})");
        hand.Send(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Middle, Position = at + new Vector2(30f, 10f), Relative = new Vector2(30f, 10f) });
        ctx.Check(view.Framing.ToTexel(at + new Vector2(30f, 10f)).DistanceTo(texel) < 0.01f, $"the middle button moves the picture");
        hand.Key(Key.Key0, ctrl: true);
        ctx.Check(Mathf.IsEqualApprox(view.Framing.Zoom, fitted), $"Ctrl+0 fits it again");
    }

    private static void CheckBrush(TestContext ctx, Hand hand)
    {
        var bench = hand.Bench;
        bench.Pen.Ink = PaintInk.Zone2;
        bench.Pen.Size = 20;
        hand.Drag(new Vector2(100f, 100f), new Vector2(200f, 100f));
        ctx.Check(hand.At(150, 100).Zones == (0, 255, 0) && hand.At(150, 120).Zones != (0, 255, 0), $"the brush paints zone 2 at its size ({hand.At(150, 100).Zones})");
        hand.CheckShown(ctx, "after the brush");
        hand.Key(Key.Z, ctrl: true);
        ctx.Check(hand.At(150, 100).Zones != (0, 255, 0) && !hand.Document.CanUndo, $"Ctrl+Z takes the whole stroke back");
        hand.CheckShown(ctx, "after undo");
        hand.Key(Key.Y, ctrl: true);
        ctx.Check(hand.At(150, 100).Zones == (0, 255, 0), $"Ctrl+Y brings it again");
        hand.Key(Key.Z, ctrl: true);
        hand.Key(Key.Z, ctrl: true, shift: true);
        ctx.Check(hand.At(150, 100).Zones == (0, 255, 0), $"and so does Ctrl+Shift+Z");

        bench.Pen.Colour = (10, 200, 90);
        bench.Pen.Ink = PaintInk.Paint;
        hand.Drag(new Vector2(150f, 60f), new Vector2(150f, 140f));
        ctx.Check(hand.At(150, 100).Finished == (10, 200, 90), $"free paint covers the zone");
        hand.Key(Key.E);
        hand.Drag(new Vector2(150f, 100f), new Vector2(150f, 101f));
        ctx.Check(hand.At(150, 100) is { Paint.A: 0, Zones: (0, 255, 0) }, $"E picks the eraser, which takes the free paint alone");
        hand.CheckShown(ctx, "after the eraser");

        bench.Pen.Ink = PaintInk.Dark;
        hand.Key(Key.B);
        hand.Drag(new Vector2(200f, 200f), new Vector2(200f, 200f));
        ctx.Check(hand.At(200, 200).Shading == (0, 0, 0), $"dark goes into the shading");
    }

    private static void CheckShapes(TestContext ctx, Hand hand)
    {
        var bench = hand.Bench;
        bench.Pen.Colour = (250, 0, 250);
        bench.Pen.Ink = PaintInk.Paint;
        bench.Pen.Size = 6;
        bool On(int x, int y) => hand.At(x, y).Finished == (250, 0, 250);
        foreach (var (key, name, filled, inside, outside) in new[]
        {
            (Key.L, "line", true, new Vector2I(350, 250), new Vector2I(390, 210)),
            (Key.R, "filled rectangle", true, new Vector2I(398, 298), new Vector2I(410, 250)),
            (Key.R, "rectangle's outline", false, new Vector2I(300, 250), new Vector2I(350, 250)),
            (Key.O, "filled ellipse", true, new Vector2I(350, 250), new Vector2I(304, 204)),
            (Key.O, "ellipse's outline", false, new Vector2I(400, 250), new Vector2I(350, 250)),
        })
        {
            hand.Key(key);
            bench.Pen.Filled = filled;
            hand.Press(new Vector2(300f, 200f));
            hand.Move(new Vector2(400f, 300f));
            bool early = On(inside.X, inside.Y);
            hand.Release(new Vector2(400f, 300f));
            bench.Settle();
            ctx.Check(!early && On(inside.X, inside.Y) && !On(outside.X, outside.Y), $"a {name} is painted on the release ({hand.At(inside.X, inside.Y).Finished}, {hand.At(outside.X, outside.Y).Finished} outside)");
            if (key == Key.O && filled)
            {
                hand.CheckShown(ctx, $"after the {name}");
            }

            hand.Key(Key.Z, ctrl: true);
            ctx.Check(!On(inside.X, inside.Y), $"and one undo takes it back");
        }

        hand.Press(new Vector2(300f, 200f));
        hand.Move(new Vector2(400f, 300f));
        hand.Key(Key.Escape);
        hand.Release(new Vector2(400f, 300f));
        ctx.Check(!On(400, 250) && hand.Editor.Dialog == null, $"Escape drops a shape and leaves the window open");
    }

    private static void CheckFill(TestContext ctx, Hand hand)
    {
        var bench = hand.Bench;
        hand.Key(Key.G);
        var plane = bench.Plane.Faces!;
        var target = bench.Texture.Target!.Value;
        bench.Pen.Colour = (1, 2, 3);
        bench.Pen.Ink = PaintInk.Paint;
        bench.Pen.Tolerance = 255;
        var from = new Vector2I(512, 100);
        var island = plane.Island(target, from.X, from.Y);
        ctx.Check(island != null, $"the wing has an island at {from}");
        if (island != null)
        {
            hand.Drag(from, from);
            int bare = 0, beyond = 0;
            for (int y = 0; y < 512; y++)
            {
                for (int x = 0; x < 1024; x++)
                {
                    bool painted = hand.At(x, y).Finished == (1, 2, 3), held = island.Area.Has(x, y) && island.Row(x, y)[0] != 0;
                    bare += held && !painted ? 1 : 0;
                    beyond += painted && !held ? 1 : 0;
                }
            }

            ctx.Check(bare == 0 && beyond == 0, $"a fill takes its island and the margin, and no more ({bare} bare, {beyond} beyond)");
            hand.CheckShown(ctx, "after the fill");
            hand.Key(Key.Z, ctrl: true);
        }

        bench.Pen.Tolerance = 24;
        hand.Key(Key.I);
        hand.Drag(new Vector2(150f, 130f), new Vector2(150f, 130f));
        ctx.Check(bench.Pen.Colour == hand.At(150, 130).Finished && bench.Pen.Colour == (10, 200, 90), $"the picker takes the colour on the plane ({bench.Pen.Colour})");
        bench.Pen.Ink = PaintInk.Zone1;
        hand.Drag(new Vector2(190f, 100f), new Vector2(190f, 100f));
        ctx.Check(bench.Pen.Ink == PaintInk.Zone2, $"and the zone for a brush that paints zones ({bench.Pen.Ink})");
    }

    private static void CheckViews(TestContext ctx, Hand hand)
    {
        var bench = hand.Bench;
        hand.Key(Key.B);
        bench.Pen.Size = 20;
        foreach (var (kind, label, ink) in new[]
        {
            (PaintViewKind.Zones, "paint.zones", PaintInk.Zone3), (PaintViewKind.Paint, "paint.free_paint", PaintInk.Paint), (PaintViewKind.Surface, "paint.surface", PaintInk.Light),
        })
        {
            bench.Layers.FindChildren("*", "Button", true, false).OfType<Button>().Last(b => b.Text == Lines.Text(label)).EmitSignal(BaseButton.SignalName.Pressed);
            ctx.Check(bench.Texture.Kind == kind, $"the {kind} button shows that view");
            bench.Pen.Ink = ink;
            hand.Drag(new Vector2(600f, 300f), new Vector2(700f, 330f));
            ctx.Check(bench.Texture.Kind == kind, $"paint of its layer leaves it open");
            hand.CheckShown(ctx, $"the {kind} view after a stroke");
        }

        ctx.Check(bench.Texture.Shown!.Chain[((315 * 1024) + 650) * 4] == 255, $"light shows white on the surface view");
        bench.Pen.Ink = PaintInk.Zone1;
        hand.Drag(new Vector2(600f, 400f), new Vector2(610f, 400f));
        ctx.Check(bench.Texture.Kind == PaintViewKind.Finished, $"paint of a layer the view hides brings the finished view back");
    }

    private static void CheckOneStep(TestContext ctx, Hand hand)
    {
        var bench = hand.Bench;
        bench.Pen.Colour = (90, 90, 250);
        bench.Pen.Ink = PaintInk.Paint;
        bool On(int x, int y) => hand.At(x, y).Finished == (90, 90, 250);
        hand.Press(new Vector2(20f, 400f));
        hand.Move(new Vector2(-300f, 400f));
        hand.Move(new Vector2(-300f, 440f));
        hand.Move(new Vector2(20f, 440f));
        hand.Release(new Vector2(20f, 440f));
        ctx.Check(On(10, 400) && On(10, 440), $"a stroke goes on past the view's edge and back");
        hand.Key(Key.Z, ctrl: true);
        ctx.Check(!On(10, 400) && !On(10, 440), $"as one step");

        hand.Press(new Vector2(100f, 400f));
        hand.Move(new Vector2(150f, 400f));
        bench.GetChildren().OfType<PaintHand>().Single()._Notification((int)Node.NotificationApplicationFocusOut);
        ctx.Check(hand.Document.CanUndo && On(150, 400), $"lost focus ends the stroke and keeps it");
        hand.Move(new Vector2(250f, 400f));
        ctx.Check(!On(220, 400), $"and the mouse paints nothing more before the next press");
        hand.Release(new Vector2(250f, 400f));

        ctx.Check(hand.Editor.Save() && hand.Editor.Session is { Unsaved: false }, $"a save with the stroke in it");
        hand.Key(Key.Z, ctrl: true);
        ctx.Check(!On(150, 400) && hand.Editor.Session is { Unsaved: true }, $"undo reaches past the save and leaves the job unsaved");
    }

    private static void CheckKeys(TestContext ctx, Hand hand)
    {
        hand.Drag(new Vector2(100f, 400f), new Vector2(150f, 400f));
        var field = new LineEdit { Text = "red" };
        hand.Bench.AddChild(field);
        field.GrabFocus();
        field.CaretColumn = 3;
        hand.Key(Key.X, unicode: 'x');
        ctx.Check(field.Text == "redx", $"the field takes the typed letter ({field.Text})");
        hand.Key(Key.Z, ctrl: true);
        ctx.Check(field.Text != "redx" && hand.At(120, 400).Finished == (90, 90, 250), $"Ctrl+Z in a text field undoes the typing alone ({field.Text})");
        hand.Key(Key.Z, ctrl: true);
        hand.Key(Key.E, unicode: 'e');
        ctx.Check(hand.At(120, 400).Finished == (90, 90, 250) && hand.Bench.Tools.Tool is { Erases: false }, $"also when nothing is left to undo there, and a letter picks no tool");
        hand.Bench.RemoveChild(field);
        field.QueueFree();
    }

    // Through the field each picker has itself, in the window it opens.
    private static void CheckHex(TestContext ctx, Hand hand)
    {
        var bench = hand.Bench;
        var layers = bench.Layers;
        foreach (var (button, name, now) in new (ColorPickerButton, string, Func<string>)[]
        {
            (layers.ColourButtons[1], "job colour", () => Html(hand.Editor.Session!.Job.Colors[1])),
            (layers.FreeColour, "free paint", () => Html(new[] { bench.Pen.Colour.R, bench.Pen.Colour.G, bench.Pen.Colour.B })),
        })
        {
            // The refused texts come after a colour none of them could give.
            foreach (var (text, want) in new[]
            {
                ("#12ab9f", "12ab9f"), ("34CD56", "34cd56"), ("  #A0b1C2 ", "a0b1c2"), ("f80", "ff8800"), ("#0aF", "00aaff"),
                ("nonsense", "00aaff"), ("#12", "00aaff"), ("12345", "00aaff"), ("12ab9g", "00aaff"), ("", "00aaff"), ("#11223300", "112233"), ("44556680", "445566"), ("#f802", "ff8800"),
            })
            {
                foreach (var (typed, enter) in new[] { (true, true), (false, false) })
                {
                    var field = Open(button);
                    field.SelectAll();
                    if (typed && text.Length > 0)
                    {
                        text.ToList().ForEach(c => Push(field, Key.None, unicode: c));
                    }
                    else
                    {
                        // What a paste does with the text of the clipboard, which belongs to the player.
                        field.DeleteText(0, field.Text.Length);
                        field.InsertTextAtCaret(text);
                        field.EmitSignal(LineEdit.SignalName.TextChanged, field.Text);
                    }

                    if (enter)
                    {
                        Push(field, Key.Enter);
                    }

                    button.GetPopup().Hide();
                    ctx.Check(now() == want && button.Color.A == 1f, $"{name}: '{text}' {(typed ? "typed" : "pasted")} {(enter ? "with Enter" : "and the picker closed")} gives {now()} (wanted {want}, alpha {button.Color.A:0.00})");
                }
            }
        }

        // The editor's key handling sees nothing of what the picker's window gets.
        var last = Open(layers.FreeColour);
        bool could = hand.Document.CanUndo;
        var tool = bench.Tools.Tool;
        Push(last, Key.Z, ctrl: true);
        Push(last, Key.B, unicode: 'b');
        Push(last, Key.E, unicode: 'e');
        ctx.Check(could && !hand.Document.CanRedo && bench.Tools.Tool == tool, $"Ctrl+Z and letters in the hex field reach no paint tool ({last.Text})");
        layers.FreeColour.GetPopup().Hide();
    }

    private static LineEdit Open(ColorPickerButton button)
    {
        button.EmitSignal(BaseButton.SignalName.Pressed);
        button.GetPopup().Popup();
        var field = PaintLayerPanel.HexField(button.GetPicker())!;
        field.GrabFocus();
        field.Edit();
        return field;
    }

    private static void Push(LineEdit field, Key key, bool ctrl = false, char unicode = '\0')
    {
        foreach (bool pressed in new[] { true, false })
        {
            field.GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, Unicode = unicode, Pressed = pressed });
        }
    }

    private static string Html(byte[] rgb) => Color.Color8(rgb[0], rgb[1], rgb[2]).ToHtml(false);

    private static void CheckFull(TestContext ctx, Hand hand)
    {
        var target = hand.Bench.Texture.Target!.Value;
        var other = hand.Document.Targets.First(t => t.Surface == null && t.Skin != target.Skin);
        hand.Document.Begin(new PaintBrush(PaintLayer.Paint, 9, 9, 9));
        for (int i = 0; hand.Document.CanPaint(other) && i < 1000; i++)
        {
            hand.Document.Dab(target with { Surface = $"made-up_{i}" }, 10, 10);
        }

        hand.Document.End();
        hand.Bench.Skins.Pick(other.Skin);
        hand.Bench.Look(PaintViewKind.Finished);
        hand.Press(new Vector2(20f, 20f));
        hand.Release(new Vector2(20f, 20f));
        ctx.Check(hand.Editor.Messages.Visible && hand.Editor.Messages.Text == Lines.Text("paint.full"), $"a plane with no room left says so ({hand.Editor.Messages.Text})");
        hand.Key(Key.Z, ctrl: true);
        hand.Drag(new Vector2(20f, 20f), new Vector2(20f, 20f));
        ctx.Check(!hand.Editor.Messages.Visible, $"and the next stroke that works clears it");
    }

    // The player's mouse and keys. Points are texels, sent as the view's pixels.
    internal sealed class Hand
    {
        public Hand(TestContext ctx, PaintEditor editor, int scale)
        {
            Editor = editor;
            Bench.Skins.Pick(Wing);
            Bench.Repaint();

            // A suite runs inside one frame, so no container has given the view its size.
            Bench.Texture.Canvas.Size = new Vector2(900f, 500f);
            _ = Bench.Plane.Faces;
            Editor.Step(Dt);
            ctx.Check(!Bench.ShowsTexture || (Bench.Texture.Target is { Skin: Wing } && Bench.Texture.Picture?.GetWidth() == 256 * scale), $"the wing shows at {scale}x");
        }

        public PaintEditor Editor { get; }

        public PaintWorkbench Bench => Editor.Bench;

        public PaintDocument Document => Bench.Document!;

        public PaintPick At(int x, int y) => Document.Pick(Bench.Texture.Target!.Value, x, y)!.Value;

        public void Send(InputEvent @event) => Bench.Texture.Canvas.EmitSignal(Control.SignalName.GuiInput, @event);

        public void Press(Vector2 texel) => Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left, Pressed = true, Position = Bench.Texture.Framing.ToView(texel) });

        public void Move(Vector2 texel) => Send(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Left, Position = Bench.Texture.Framing.ToView(texel) });

        public void Release(Vector2 texel) => Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = Bench.Texture.Framing.ToView(texel) });

        public void Drag(Vector2 from, Vector2 to)
        {
            Press(from);
            Move(to);
            Release(to);
        }

        public void Key(Key key, bool ctrl = false, bool shift = false, char unicode = '\0')
        {
            foreach (bool pressed in new[] { true, false })
            {
                Bench.GetViewport().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, ShiftPressed = shift, Unicode = unicode, Pressed = pressed });
            }
        }

        // What areas alone made of the texture, against the same view tinted whole with Godot's mipmaps. That it reaches the
        // renderer is the paint-upload suite's check, since a headless one keeps no second picture.
        public void CheckShown(TestContext ctx, string when)
        {
            Editor.Step(Dt);
            var skin = new PaintViews().Of(Document.Finished(Bench.Texture.Target!.Value), Bench.Texture.Kind);
            using var whole = Image.CreateFromData(skin.Width, skin.Height, false, Image.Format.Rgba8, PlanePainter.Tinted(skin, Bench.Colours!));
            whole.GenerateMipmaps();
            ctx.Check(Bench.Texture.Shown!.Chain.SequenceEqual(whole.GetData()), $"the texture shown equals a whole rebuild, mipmaps included, {when}");
        }
    }
}
