using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Mech3;
using CSVM.UI.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The paint editor's tools on the 3D view, driven by mouse and key events, with the flat view beside it and
/// without. The job lies in the run's scratch.</summary>
internal static class PaintPlaneSuites
{
    private const string Devastator = "player_pfighter";
    private const string Wing = "dev_wing";
    private const float Dt = 1f / 60f;

    [Suite("paint-plane",
        "a stroke on the paint editor's 3D view, driven by input events, from the Devastator's body to its wing: it fills every "
        + "pixel of its way, shows on the plane as it comes, undoes in one step also before its last projection is in, and "
        + "survives lost focus, a save and the closing window. The brush's edge marks what it paints, the plane turns and zooms, "
        + "and a click opens the texture under it")]
    internal static void Plane(TestContext ctx) => PaintToolSuites.Open(ctx, "paint-plane", 4, flat =>
    {
        var hand = new PlaneHand(flat);
        CheckCamera(ctx, hand);
        var (from, to) = hand.Seam();
        CheckStroke(ctx, hand, from, to);
        CheckEdge(ctx, hand, to);
        CheckTools(ctx, hand, to);
        CheckPending(ctx, hand, from, to);

        // The window closes in the middle of a stroke, and the recovery copy has it.
        hand.Press(from);
        hand.Move(to);
        flat.Editor.GetParent().RemoveChild(flat.Editor);
        ctx.Check(hand.On(to), $"a window that closes in a stroke keeps it");
    });

    [Suite("paint-plane-flown",
        "what strokes on both views of the paint editor leave in the textures its plane wears is what the saved job's plane "
        + "flies in, byte for byte, mipmaps and alpha included")]
    internal static void Flown(TestContext ctx) => PaintToolSuites.Open(ctx, "paint-plane-flown", 4, flat => CheckFlown(ctx, new PlaneHand(flat)));

    [Suite("paint-plane-alone",
        "the paint editor with its flat view hidden: the plane takes its place, all that serves the flat view goes, and every "
        + "tool paints and undoes there. Shown again, the flat view has its texture, zoom and view, and holds the paint. The "
        + "choice is kept in the options file alone, and an editor without one neither reads nor writes it")]
    internal static void Alone(TestContext ctx)
    {
        string dir = Path.Combine(ctx.ScratchDir, "paint-plane-alone-options");
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }

        var store = new OptionsStore(dir);
        PaintToolSuites.Open(ctx, "paint-plane-alone", 4, flat =>
        {
            ctx.Check(flat.Bench.ShowsTexture && !File.Exists(Path.Combine(dir, OptionsStore.FileName)), $"the flat view shows at first, and opening saves nothing");
            CheckAlone(ctx, new PlaneHand(flat), store);
        }, store);
        PaintToolSuites.Open(ctx, "paint-plane-alone", 1, flat => ctx.Check(!flat.Bench.ShowsTexture, $"the next visit starts as the last was left"), store);
        PaintToolSuites.Open(ctx, "paint-plane-alone", 1, flat =>
        {
            ctx.Check(flat.Bench.ShowsTexture, $"an editor without the player's options starts on both views");
            flat.Bench.Layers.Texture.ButtonPressed = false;
            ctx.Check(!flat.Bench.ShowsTexture, $"and can hide one all the same");
        });
    }

    private static void CheckCamera(TestContext ctx, PlaneHand hand)
    {
        var view = hand.View;
        var corners = hand.Bench.Plane.Faces!.Faces.Where(f => f.Own != null).Select(f => view.Project(f.A.Godot())).ToList();
        ctx.Check(corners.All(p => p is { X: > 0f, Y: > 0f } q && q.X < view.Size.X && q.Y < view.Size.Y), $"the whole plane shows at rest");
        float across = (corners.Max(p => p!.Value.X) - corners.Min(p => p!.Value.X)) / view.Size.X, up = (corners.Max(p => p!.Value.Y) - corners.Min(p => p!.Value.Y)) / view.Size.Y;
        ctx.Check(MathF.Max(across, up) > 0.8f, $"and fills its view ({across:0.00} of the width, {up:0.00} of the height)");

        var at = hand.Seam().To;
        var hit = hand.Hit(at)!.Value;
        hand.Send(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = at });
        hand.Step();
        ctx.Check(hand.View.Eye.DistanceTo(hit.At) < view.Eye.DistanceTo(hit.At) * 0.95f && hand.View.Project(hit.At)!.Value.DistanceTo(at) < 0.5f, $"the wheel zooms about the place under the mouse");
        hand.Flat.Key(Key.Key0, ctrl: true);
        hand.Step();
        ctx.Check(hand.View.Eye.DistanceTo(view.Eye) < 0.01f, $"Ctrl+0 shows the whole plane again");

        hand.Send(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Middle, Position = at, Relative = new Vector2(60f, 0f) });
        hand.Step();
        var turned = hand.View;
        ctx.Check(turned != view, $"the middle button turns the plane");
        hand.Send(new InputEventKey { Keycode = Key.Left, Pressed = true });
        hand.Step();
        ctx.Check(hand.View != turned && !hand.Document.CanUndo, $"and so do the arrow keys, and neither paints");
    }

    private static void CheckStroke(TestContext ctx, PlaneHand hand, Vector2 from, Vector2 to)
    {
        var bench = hand.Bench;
        byte[] Shared() => hand.Document.Targets.Where(t => t.Surface == null).Select(hand.Document.Finished).SelectMany(b => b.Shading.Concat(b.Overlay ?? Array.Empty<byte>())).ToArray();
        byte[] before = Shared();
        hand.Ink(10, 200, 90, 24);
        bench.Skins.Pick("dev_engine");
        hand.Press(from);
        ctx.Check(bench.Skins.Skin == hand.Hit(from)!.Value.Target!.Value.Skin, $"a press opens the texture under it ({bench.Skins.Skin})");
        hand.Move(from.Lerp(to, 0.5f));
        var view = hand.View;
        hand.Send(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = to });
        hand.Send(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Left | MouseButtonMask.Right, Position = from.Lerp(to, 0.75f), Relative = new Vector2(50f, 0f) });
        hand.Step();
        ctx.Check(hand.View == view, $"the plane stands still in a stroke");
        for (int i = 0; i < 2000 && !hand.On(from.Lerp(to, 0.7f)); i++)
        {
            System.Threading.Thread.Sleep(1);
            hand.Step();
        }

        ctx.Check(hand.On(from.Lerp(to, 0.7f)), $"the stroke shows while the button is down");
        hand.Move(to);
        ctx.Check(bench.Skins.Skin == hand.Hit(from)!.Value.Target!.Value.Skin, $"and moving on to another texture opens none");
        hand.Release(to);
        bench.Settle();
        hand.Step();
        int bare = Enumerable.Range(0, 1001).Count(i => !hand.On(from.Lerp(to, i / 1000f)));
        var copies = hand.Copies();
        ctx.Check(bare == 0 && copies.Select(t => t.Skin).Distinct().Count() > 1, $"it fills its way over {string.Join(", ", copies.Select(t => $"{t.Skin}/{t.Surface}"))} ({bare} points bare)");
        ctx.Check(before.AsSpan().TrimEnd((byte)0).SequenceEqual(Shared().AsSpan().TrimEnd((byte)0)), $"and leaves the shared textures alone");
        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(!hand.Document.CanUndo && hand.Copies().Count == 0, $"one undo takes all of it back, the surfaces' copies too");
        hand.Flat.Key(Key.Y, ctrl: true);
        ctx.Check(hand.On(to) && hand.Copies().Count == copies.Count, $"and redo brings it again");
        hand.Flat.Key(Key.Z, ctrl: true);
        hand.Step();
    }

    // The ring the brush shows against what one click paints.
    private static void CheckEdge(TestContext ctx, PlaneHand hand, Vector2 at)
    {
        hand.Flat.Key(Key.B);
        hand.Ink(250, 250, 0, 40);
        var ring = hand.Bench.Plane.Ring(at, 40f);
        ctx.Check(ring != null, $"the brush shows its edge on the wing");
        if (ring == null)
        {
            return;
        }

        var surface = hand.Hit(at)!.Value.Target;
        hand.Click(at);
        var beside = ring.Where(p => hand.Hit(at.Lerp(p, 1.15f))?.Target == surface).ToList();
        int within = beside.Count(p => hand.On(at.Lerp(p, 0.85f))), beyond = beside.Count(p => hand.On(at.Lerp(p, 1.15f)));
        ctx.Check(beside.Count > 20 && within == beside.Count && beyond == 0, $"and a click paints up to it ({within} of {beside.Count} just inside, {beyond} just outside)");
        hand.Flat.Key(Key.Z, ctrl: true);
    }

    private static void CheckTools(TestContext ctx, PlaneHand hand, Vector2 at)
    {
        var bench = hand.Bench;
        var (low, high) = (at - new Vector2(22f, 12f), at + new Vector2(22f, 12f));
        Vector2 edge = new(low.X, at.Y), corner = low + new Vector2(2f, 2f), middle = at + new Vector2(6f, 0f);
        hand.Ink(250, 0, 250, 4);
        foreach (var (key, name, filled, inside, outside) in new[]
        {
            (Key.L, "line", true, at, corner + new Vector2(30f, 0f)),
            (Key.R, "filled rectangle", true, corner, low - new Vector2(4f, 4f)),
            (Key.R, "rectangle's outline", false, edge, middle),
            (Key.O, "filled ellipse", true, at, corner),
            (Key.O, "ellipse's outline", false, edge, middle),
        })
        {
            hand.Flat.Key(key);
            bench.Pen.Filled = filled;
            hand.Press(low);
            hand.Move(high);
            bench.Plane.Step(Dt);
            bool early = hand.Document.Targets.Any(t => t.Surface != null);
            hand.Release(high);
            bench.Settle();
            ctx.Check(!early && hand.On(inside) && !hand.On(outside), $"a {name} is painted on the release ({hand.At(inside)?.Finished}, {hand.At(outside)?.Finished} outside)");
            hand.Flat.Key(Key.Z, ctrl: true);
            ctx.Check(!hand.Document.CanUndo, $"and one undo takes it back");
        }

        hand.Press(low);
        hand.Move(high);
        hand.Flat.Key(Key.Escape);
        hand.Release(high);
        bench.Settle();
        ctx.Check(!hand.Document.CanUndo && hand.Flat.Editor.Dialog == null, $"Escape drops a shape and leaves the window open");

        hand.Flat.Key(Key.G);
        bench.Pen.Tolerance = 255;
        hand.Click(at);
        ctx.Check(hand.On(at) && hand.On(middle) && hand.Copies().Count == 1, $"a fill takes the surface under it ({string.Join(", ", hand.Copies())})");
        hand.Ink(1, 2, 3, 12);
        hand.Flat.Key(Key.I);
        hand.Click(at);
        ctx.Check(bench.Pen.Colour == (250, 0, 250), $"the picker takes the colour on the plane ({bench.Pen.Colour})");
        hand.Flat.Key(Key.E);
        hand.Click(at);
        ctx.Check(hand.At(at) is { Paint.A: 0 } && hand.At(at + new Vector2(24f, 0f)) is { Paint.A: 255 }, $"the eraser takes the paint off under it alone ({hand.At(at)}, {hand.At(at + new Vector2(24f, 0f))})");
        hand.Flat.Key(Key.Z, ctrl: true);
        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(!hand.Document.CanUndo, $"both as a step of their own");
        hand.Flat.Key(Key.B);
    }

    // The same job as the game flies it.
    private static void CheckFlown(TestContext ctx, PlaneHand hand)
    {
        var (from, to) = hand.Seam();
        hand.Ink(10, 200, 90, 24);
        hand.Drag(from, to);
        hand.Step();
        hand.Ink(200, 20, 90, 12);
        hand.Drag(to, from);
        hand.Bench.Pen.Ink = PaintInk.Zone2;
        hand.Click(to);
        hand.Flat.Drag(new Vector2(200f, 200f), new Vector2(300f, 220f));
        hand.Step();
        ctx.Check(hand.Flat.Editor.Save(), $"the job is saved");
        using var textures = new TextureArchive(ctx.ChapterTextures("C1"));
        var flown = new PlaneBuilder(ctx.Planes, textures, scheme: PaintJobs.Current.WearItsOwn(new PaintScheme { Pattern = "FORTUNE" }, hand.Flat.Editor.Session!.Id, Devastator));
        var model = flown.Build(Devastator);
        try
        {
            var live = hand.Bench.Plane.Stage!.Builder!.Painter!;
            int same = 0;
            var other = new List<string>();

            // A skin nobody painted flies in its pattern as it is, which the editor shows enlarged.
            var painted = hand.Flat.Editor.Session!.Job.Planes[Devastator].Skins;
            foreach (var (skin, surface) in hand.Document.Targets.Where(t => painted.ContainsKey(t.Skin) && (t.Surface != null || t.Skin == Wing)))
            {
                var shown = surface == null ? live.Substitute(skin, null) : live.CopyFor(skin, surface);
                var want = surface == null ? flown.Painter!.Substitute(skin, null) : flown.Painter!.CopyFor(skin, surface);
                if (shown == null || want == null || !Bytes(shown).SequenceEqual(Bytes(want)))
                {
                    other.Add($"{skin}/{surface}");
                }
                else
                {
                    same++;
                }
            }

            ctx.Check(other.Count == 0 && hand.Copies().Count > 1, $"{same} textures of the plane in the editor are those it flies in, mipmaps and alpha included (other: {string.Join(", ", other)})");
        }
        finally
        {
            model.Free();
        }
    }

    // Each interruption comes while projections are still out.
    private static void CheckPending(TestContext ctx, PlaneHand hand, Vector2 from, Vector2 to)
    {
        hand.Ink(90, 90, 250, 30);
        void Whole()
        {
            hand.Press(from);
            for (int i = 1; i <= 12; i++)
            {
                hand.Move(from.Lerp(to, i / 12f));
            }
        }

        Whole();
        hand.Release(to);
        hand.Flat.Key(Key.Z, ctrl: true);
        hand.Bench.Settle();
        ctx.Check(!hand.Document.CanUndo && hand.Copies().Count == 0, $"undo right after the release takes the whole stroke, and nothing of it comes later");

        for (int i = 0; i < 5; i++)
        {
            Whole();
            hand.Release(to);
        }

        hand.Bench.Settle();
        int steps = 0;
        for (; hand.Document.CanUndo; steps++)
        {
            hand.Document.Undo();
        }

        ctx.Same(5, steps, $"undo steps of five strokes on each other's heels");

        Whole();
        hand.Bench.GetChildren().OfType<PaintHand>().Single()._Notification((int)Node.NotificationApplicationFocusOut);
        hand.Move(from + new Vector2(0f, 40f));
        hand.Bench.Settle();
        ctx.Check(hand.On(to), $"lost focus ends the stroke and keeps all of it");
        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(!hand.Document.CanUndo, $"as one step");

        Whole();
        ctx.Check(hand.Flat.Editor.Save() && hand.On(to) && hand.Flat.Editor.Session is { Unsaved: false }, $"a save in a stroke has all of it");
        hand.Release(to);
        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(!hand.Document.CanUndo, $"as one step too");

        // A press on the flat view and one beside the plane.
        hand.Press(from);
        hand.Move(to);
        hand.Flat.Drag(new Vector2(200f, 200f), new Vector2(210f, 200f));
        ctx.Check(hand.On(to) && hand.Bench.Texture.Target is { Surface: null }, $"a press on the flat view finishes the plane's stroke and paints the shared texture");
        hand.Release(to);
        hand.Flat.Key(Key.Z, ctrl: true);
        hand.Flat.Key(Key.Z, ctrl: true);
        hand.Click(new Vector2(2f, 2f));
        ctx.Check(!hand.Document.CanUndo, $"a click beside the plane paints nothing and is no undo step");
    }

    private static void CheckAlone(TestContext ctx, PlaneHand hand, OptionsStore store)
    {
        var bench = hand.Bench;
        var layers = bench.Layers;
        hand.Flat.Send(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = new Vector2(200f, 100f) });
        bench.Look(PaintViewKind.Paint);
        float zoom = bench.Texture.Framing.Zoom;
        var flatOnly = new Control[] { bench.Texture, bench.Skins, layers.Outline, layers.Fitting }
            .Concat(layers.FindChildren("*", "Button", true, false).OfType<Button>().Where(b => b.Text == Lines.Text("paint.zones") && b.GetParent() == layers.Outline.GetParent())).ToList();
        ctx.Check(flatOnly.Count == 5 && flatOnly.All(c => c.IsVisibleInTree()), $"the flat view and {flatOnly.Count - 1} of its controls show");
        layers.Texture.ButtonPressed = false;
        ctx.Check(!flatOnly.Any(c => c.IsVisibleInTree()) && bench.Plane.IsVisibleInTree() && layers.Texture.IsVisibleInTree(), $"the switch hides all of them, not the plane or itself");
        ctx.Check(store.Load().PaintTextureView == false, $"and the choice is saved");
        ctx.Check(!File.ReadAllText(Path.Combine(PaintJobs.Current.Folder!, hand.Flat.Editor.Session!.Id, PaintJobFile.DefinitionFile)).Contains("textureView", StringComparison.OrdinalIgnoreCase), $"in no paint job");

        var (from, to) = hand.Seam();
        hand.Flat.Key(Key.B);
        CheckStroke(ctx, hand, from, to);
        CheckEdge(ctx, hand, to);
        CheckTools(ctx, hand, to);
        var eye = hand.View.Eye;
        hand.Flat.Key(Key.Plus);
        hand.Step();
        ctx.Check(hand.View.Eye != eye && bench.Texture.Framing.Zoom == zoom, $"the zoom keys zoom the plane");
        hand.Flat.Key(Key.Minus);
        hand.Step();

        hand.Ink(10, 200, 90, 24);
        hand.Drag(from, to);
        hand.Drag(to, to);
        var hit = hand.Hit(to)!.Value;
        ctx.Check(!bench.ShowsTexture && hand.On(to), $"a stroke leaves the flat view hidden");
        layers.Texture.ButtonPressed = true;
        hand.Step();
        ctx.Check(flatOnly.All(c => c.IsVisibleInTree()) && store.Load().PaintTextureView == true, $"the same switch brings all of it back");
        ctx.Check(bench.Texture.Target == hit.Target && bench.Skins.Skin == hit.Target!.Value.Skin && bench.Texture.Kind == PaintViewKind.Paint, $"on the texture last painted and in its view ({bench.Texture.Target}, {bench.Texture.Kind})");
        var shown = bench.Texture.Shown!.Chain.Slice(((hit.Y * bench.Texture.Picture!.GetWidth()) + hit.X) * 4, 3).ToArray();
        ctx.Check(shown.SequenceEqual(new byte[] { 10, 200, 90 }), $"and it holds the paint ({string.Join(",", shown)})");

        bench.OpenShared();
        ctx.Check(bench.Texture.Target is { Surface: null } && bench.Texture.Framing.Zoom == zoom, $"a pick in the list shows the shared texture, at the zoom it had ({zoom:0.00}, {bench.Texture.Framing.Zoom:0.00})");
        layers.Texture.ButtonPressed = false;
    }

    private static byte[] Bytes(ImageTexture texture)
    {
        using var image = TextureUpload.ReadBack(texture);
        return image.GetData();
    }

    // The player's mouse on the 3D view. Points are the view's pixels.
    private sealed class PlaneHand
    {
        private (PaintView View, Vector2 From, Vector2 To)? _seam;

        public PlaneHand(PaintToolSuites.Hand flat)
        {
            // A suite runs inside one frame, so no container has given the view its size.
            (Flat, flat.Bench.Plane.Frame.Size) = (flat, new Vector2(900f, 600f));
            Step();
        }

        public PaintToolSuites.Hand Flat { get; }

        public PaintWorkbench Bench => Flat.Bench;

        public PaintDocument Document => Flat.Document;

        public PaintView View => Bench.Plane.View!;

        public List<PaintTarget> Copies() => Document.Targets.Where(t => t.Surface != null).ToList();

        public PaintHit? Hit(Vector2 at) => Bench.Plane.Faces!.Pick(View, at);

        public PaintPick? At(Vector2 at) => Hit(at) is { Target: { } target } hit ? Document.Pick(target, hit.X, hit.Y) ?? Document.Pick(target with { Surface = null }, hit.X, hit.Y) : null;

        public bool On(Vector2 at) => At(at)?.Finished == Bench.Pen.Colour;

        public void Ink(byte r, byte g, byte b, int size) => (Bench.Pen.Colour, Bench.Pen.Ink, Bench.Pen.Size, Bench.Pen.Hardness) = ((r, g, b), PaintInk.Paint, size, 100);

        public void Step() => Flat.Editor.Step(Dt);

        public void Send(InputEvent @event) => Bench.Plane.Frame.EmitSignal(Control.SignalName.GuiInput, @event);

        public void Press(Vector2 at) => Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left, Pressed = true, Position = at });

        public void Move(Vector2 at) => Send(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Left, Position = at });

        public void Release(Vector2 at) => Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = at });

        public void Click(Vector2 at) => Drag(at, at);

        public void Drag(Vector2 from, Vector2 to)
        {
            Press(from);
            Move(to);
            Release(to);
            Bench.Settle();
        }

        // The longest way from another texture onto the wing on which the mouse is over paint all along.
        public (Vector2 From, Vector2 To) Seam()
        {
            var view = View;
            if (_seam is { } known && known.View == view)
            {
                return (known.From, known.To);
            }

            var seen = new List<(Vector2 At, string Skin)>();
            for (float y = 30f; y < view.Size.Y - 30f; y += 10f)
            {
                for (float x = 30f; x < view.Size.X - 30f; x += 10f)
                {
                    if (Hit(new Vector2(x, y)) is { Target: { } target })
                    {
                        seen.Add((new Vector2(x, y), target.Skin));
                    }
                }
            }

            // The end has a piece of one surface around it, for the shapes.
            var ends = seen.Where(s => s.Skin == Wing && Hit(s.At)!.Value.Target is { } on && new[] { new Vector2(-26f, -16f), new Vector2(26f, 16f), new Vector2(-26f, 16f), new Vector2(26f, -16f) }.All(d => Hit(s.At + d)?.Target == on)).ToList();
            var ways = from a in seen where a.Skin != Wing from b in ends let far = a.At.DistanceTo(b.At) where far < 300f orderby far descending select (From: a.At, To: b.At);
            var way = ways.Where(w => Enumerable.Range(0, 300).All(i => Hit(w.From.Lerp(w.To, i / 299f))?.Target != null)).Take(1).ToList();
            if (way.Count == 0)
            {
                throw new InvalidOperationException($"no way onto the wing: {string.Join(", ", seen.GroupBy(s => s.Skin).Select(s => $"{s.Key} {s.Count()}"))}, {ends.Count} ends");
            }

            var (from, to) = way[0];
            _seam = (view, from, to);
            return (from, to);
        }
    }
}
