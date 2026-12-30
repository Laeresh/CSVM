using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.UI.Hangar;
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
            ctx.Check(!flat.Bench.ShowsTexture && !flat.Bench.Skins.Visible && !File.Exists(Path.Combine(dir, OptionsStore.FileName)), $"the plane stands alone at first, and opening saves nothing");
            flat.Bench.Layers.Texture.ButtonPressed = true;
            ctx.Check(flat.Bench.ShowsTexture && flat.Bench.Texture.ShowsOutline && store.Load().PaintTextureView == true, $"the switch brings the flat view with its UV outline, and is kept");
        }, store, flat: false);
        PaintToolSuites.Open(ctx, "paint-plane-alone", 4, flat =>
        {
            ctx.Check(flat.Bench.ShowsTexture, $"the next visit starts as the last was left");
            CheckAlone(ctx, new PlaneHand(flat), store);
        }, store, flat: false);
        PaintToolSuites.Open(ctx, "paint-plane-alone", 1, flat => ctx.Check(!flat.Bench.ShowsTexture, $"and so does the one after a choice for the plane alone"), store, flat: false);
        PaintToolSuites.Open(ctx, "paint-plane-alone", 1, flat =>
        {
            ctx.Check(!flat.Bench.ShowsTexture, $"an editor without the player's options starts on the plane alone");
            flat.Bench.Layers.Texture.ButtonPressed = true;
            ctx.Check(flat.Bench.ShowsTexture, $"and can show the flat view all the same");
        }, flat: false);
    }

    [Suite("paint-linked",
        "the paint editor's linked places, with the flat view hidden and shown. Off, a stroke on one wing face of the Devastator "
        + "shows there alone. On, it shows in every place the plane outlined under the mouse, over a surface's own paint too. "
        + "Undo, redo, a save and the recovery copy hold both, and Reset to Shared is one step. The flat view paints the surface "
        + "it shows and nothing beside it, and every surface has a name of its own in all three languages")]
    internal static void Linked(TestContext ctx) => PaintToolSuites.Open(ctx, "paint-linked", 4, flat =>
    {
        var hand = new PlaneHand(flat);
        ctx.Check(!hand.Bench.ShowsTexture && !hand.Bench.Layers.Surface.Linked && hand.Bench.Layers.Surface.IsVisibleInTree(), $"the plane stands alone, with the switch beside it and off");
        var at = hand.Shared();
        CheckUnlinked(ctx, hand, at);
        CheckLinked(ctx, hand, at);
        CheckReset(ctx, hand, at);
        CheckFlat(ctx, hand, at);
        CheckNames(ctx);
    }, flat: false);

    [Suite("paint-sides",
        "the six sides in the corner of the paint editor's 3D view, clicked and by key, with the flat view hidden and shown: the camera "
        + "stands straight before each with the whole Devastator in view. A stroke, the brush's edge and every tool work there. A "
        + "press on the labels paints nothing and keeps a picked item, and a side asked for in a stroke waits for none. An item "
        + "placed there comes back from a save and moves from elsewhere, and turning away brings the normal lens without a jump")]
    internal static void SidesOf(TestContext ctx) => PaintToolSuites.Open(ctx, "paint-sides", 4, flat =>
    {
        var hand = new PlaneHand(flat);
        CheckSides(ctx, hand);
        CheckGizmo(ctx, hand);
        CheckLens(ctx, hand);
        hand.Look(HangarPreviewSide.Top);
        var (from, to) = hand.Seam();
        CheckStroke(ctx, hand, from, to);
        CheckEdge(ctx, hand, to);
        CheckTools(ctx, hand, to);
        CheckSideItem(ctx, hand);
        hand.Bench.Layers.Texture.ButtonPressed = true;
        hand.Step();
        CheckSides(ctx, hand);
    }, flat: false);

    private static void CheckSides(TestContext ctx, PlaneHand hand)
    {
        var orbit = hand.Bench.Plane.Stage!.Orbit;
        foreach (var side in Enum.GetValues<HangarPreviewSide>())
        {
            hand.Turn(new Vector2(70f, 40f));
            hand.Look(side);
            var view = hand.View;
            var (yaw, pitch) = HangarPreviewCamera.Aim(side);
            var seen = hand.Bench.Plane.Faces!.Faces.Where(f => f.Own != null).Select(f => view.Project(f.A.Godot())!.Value / view.Size).ToList();
            float most = seen.Max(p => MathF.Max(MathF.Abs(p.X - 0.5f), MathF.Abs(p.Y - 0.5f))) * 2f;
            ctx.Check(orbit.Side == side && view.Ray(view.Size / 2f).DistanceTo(-HangarPreviewCamera.Toward(yaw, pitch)) < 1e-4f && most is > 0.85f and < 0.96f, $"{side}: the camera stands straight before it and the plane fills {most:0.00} of the view (flat view {hand.Bench.ShowsTexture})");
        }

        hand.Look(HangarPreviewSide.Left);
        var pylon = Loadout.CollectMarkers(hand.Bench.Plane.Stage.Model!)[$"pylon{Loadout.LeftWingPylons[0]}"];
        ctx.Check(hand.View.Eye.X < 0f && (hand.Bench.Plane.Stage.Model!.GlobalTransform.AffineInverse() * pylon.GlobalTransform).Origin.X < 0f, $"Left is the side of the left wing");
        ctx.Check(!hand.Document.CanUndo || hand.Document.Items.Count > 0, $"and none of it paints");
    }

    private static void CheckGizmo(TestContext ctx, PlaneHand hand)
    {
        var plane = hand.Bench.Plane;
        var gizmo = plane.Gizmo!;
        ctx.Check(gizmo.GetIndex() > plane.Frame.GetIndex() && gizmo.MouseFilter == Control.MouseFilterEnum.Stop && gizmo.IsVisibleInTree(), $"the labels lie over the view and keep the mouse");
        hand.Look(HangarPreviewSide.Left);
        var view = hand.View;
        var ends = gizmo.Ends().ToList();
        ctx.Check(ends.Count == 5 && ends.All(e => e.Side != HangarPreviewSide.Left) && ends.Any(e => e.Side == HangarPreviewSide.Right && e.At.DistanceTo(gizmo.CustomMinimumSize / 2f) < 0.1f), $"on the left, its label gives way to the right's");
        var front = ends.Single(e => e.Side == HangarPreviewSide.Front).At;
        ctx.Check(front.X < gizmo.CustomMinimumSize.X / 2f, $"and the nose points left, as it shows");
        hand.Gizmo(front, gizmo.CustomMinimumSize / 2f);
        ctx.Check(hand.View == view, $"a drag from one label to another is no click");
        ctx.Check(gizmo._GetTooltip(front).EndsWith('1') && gizmo._GetTooltip(new Vector2(2f, 2f)).Length == 0 && !gizmo._HasPoint(new Vector2(2f, 2f)), $"a label names its key ({gizmo._GetTooltip(front)})");

        hand.Bench.Items.Text.EmitSignal(BaseButton.SignalName.Pressed);
        hand.Bench.Settle();
        var item = hand.Bench.ItemHand.Picked;
        hand.Look(HangarPreviewSide.Front);
        ctx.Check(item != null && hand.Bench.ItemHand.Picked == item && hand.View != view, $"a click keeps the picked item");
        hand.Flat.Key(Key.Delete);
        hand.Flat.Key(Key.Z, ctrl: true);
        hand.Flat.Key(Key.Z, ctrl: true);

        foreach (var (key, ctrl, side) in new[]
        {
            (Key.Kp1, true, HangarPreviewSide.Back), (Key.Kp1, false, HangarPreviewSide.Front), (Key.Kp3, true, HangarPreviewSide.Left),
            (Key.Kp3, false, HangarPreviewSide.Right), (Key.Kp7, true, HangarPreviewSide.Bottom), (Key.Kp7, false, HangarPreviewSide.Top),
        })
        {
            hand.Flat.Key(key, ctrl: ctrl);
            hand.Swing();
            ctx.Check(plane.Stage!.Orbit.Side == side, $"{(ctrl ? "Ctrl+" : string.Empty)}{key} looks at the {side}");
        }
    }

    // Turning away from a side, and a side asked for while the mouse holds the plane.
    private static void CheckLens(TestContext ctx, PlaneHand hand)
    {
        hand.Look(HangarPreviewSide.Left);
        var middle = hand.View.Size / 2f;
        var at = hand.Hit(middle)?.At ?? hand.Bench.Plane.Faces!.Middle;
        hand.Send(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = middle });
        hand.Send(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = middle });
        hand.Step();
        float size = hand.View.PixelsPerMetre(at), far = hand.View.Eye.DistanceTo(at), last = size, jump = 0f;
        hand.Send(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Middle, Position = middle, Relative = new Vector2(2f, 1f) });
        for (int i = 0; i < 40; i++)
        {
            hand.Step();
            float now = hand.View.PixelsPerMetre(at);
            (last, jump) = (now, MathF.Max(jump, MathF.Abs((now / last) - 1f)));
        }

        ctx.Check(hand.Bench.Plane.Stage!.Orbit.Lens == 1f && hand.View.Eye.DistanceTo(at) < far / 10f && jump < 0.02f && MathF.Abs((last / size) - 1f) < 0.1f, $"a drag brings the normal lens back, {far:0} m to {hand.View.Eye.DistanceTo(at):0} m, {size:0.0} to {last:0.0} pixels a metre and at most {jump:0.000} of it a frame");

        hand.Look(HangarPreviewSide.Top);
        var (from, to) = hand.Seam();
        hand.Ink(10, 200, 90, 24);
        hand.Press(from);
        hand.Move(from.Lerp(to, 0.5f));
        var view = hand.View;
        hand.Flat.Key(Key.Kp3);
        hand.Gizmo(hand.Bench.Plane.Gizmo!.Ends().First(e => e.Side == HangarPreviewSide.Left).At);
        hand.Step();
        hand.Move(to);
        ctx.Check(hand.View == view, $"in a stroke neither a key nor a label moves the plane");
        hand.Release(to);
        hand.Bench.Settle();
        hand.Swing();
        ctx.Check(hand.View == view && hand.On(from.Lerp(to, 0.5f)) && hand.On(to), $"nor does it after, and the stroke is whole");
        hand.Flat.Key(Key.Z, ctrl: true);

        // A press while the camera is on its way holds it there.
        hand.Flat.Key(Key.Kp1);
        hand.Step();
        hand.Step();
        view = hand.View;
        hand.Press(new Vector2(2f, 2f));
        hand.Swing();
        bool held = hand.View == view;
        hand.Release(new Vector2(2f, 2f));
        hand.Swing();
        ctx.Check(held && hand.Bench.Plane.Stage.Orbit.Side == HangarPreviewSide.Front && hand.View != view, $"a press on the way holds the camera until the release");
    }

    private static void CheckSideItem(TestContext ctx, PlaneHand hand)
    {
        var (bench, editor) = (hand.Bench, hand.Flat.Editor);
        hand.Look(HangarPreviewSide.Left);
        hand.Ink(250, 240, 20, 12);
        bench.Items.Text.EmitSignal(BaseButton.SignalName.Pressed);
        bench.Settle();
        var (view, placed) = (hand.View, bench.ItemHand.Placing!);
        ctx.Check(placed.View == view && hand.Document.Items[^1].Drawn.Count > 0, $"a text placed on the left keeps that view");
        ctx.Check(editor.Save(), $"the job is saved");
        var back = PaintPlacing.Read(new PaintJobStore(PaintJobs.Current.Folder!).Load(editor.Session!.Id).Planes[Devastator].Items[^1]);
        ctx.Check(back?.View == view && back with { Image = null } == placed with { Image = null }, $"and comes back with it");
        var again = PaintStamp.Draw(back!, bench.Plane.Faces, default);
        var first = PaintStamp.Draw(placed, bench.Plane.Faces, default);
        ctx.Check(again.Count == first.Count && first.All(m => again[m.Key].Amounts.SequenceEqual(m.Value.Amounts)), $"to cover the same texels");

        hand.Turn(new Vector2(40f, 20f));
        hand.Swing();
        var at = bench.ItemHand.FrameOn(false)?.Show(new[] { placed.At })?[0];
        ctx.Check(at != null, $"its frame shows from elsewhere");
        hand.Drag(at!.Value, at.Value + new Vector2(30f, 0f));
        var moved = bench.ItemHand.Placing!;
        ctx.Check(moved.View == view && moved.At.X - placed.At.X is > 15f and < 60f && MathF.Abs(moved.At.Y - placed.At.Y) < 10f, $"where the mouse moves it along ({placed.At} to {moved.At})");
        hand.Look(HangarPreviewSide.Left);
        ctx.Check(bench.ItemHand.FrameOn(false)!.Corners()![0].DistanceTo(moved.Corners()[0]) < 0.5f, $"and back on the left the frame stands as it did");
        hand.Flat.Key(Key.Enter);
    }

    private static void CheckUnlinked(TestContext ctx, PlaneHand hand, Vector2 at)
    {
        var picker = hand.Bench.Layers.Surface;
        hand.Ink(10, 200, 90, 24);
        hand.Hover(at);
        var others = hand.Others(at);
        ctx.Check(others.Count > 0 && hand.Bench.Plane.Outline.Length == 0, $"{others.Count} other places share the texel, and off none is outlined");
        hand.Click(at);
        var target = hand.Hit(at)!.Value.Target!.Value;
        ctx.Check(hand.On(at) && hand.Copies().SequenceEqual(new[] { target }) && others.All(p => !hand.Shows(p, at)), $"a stroke shows on {target.Surface} alone");
        ctx.Check(picker.Surface == target.Surface && picker.List.Text == PaintSurfacePicker.NameOf(target.Surface!), $"which the list names ({picker.List.Text})");
        CheckKept(ctx, hand, at, others, linked: false);
        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(!hand.On(at) && hand.Copies().Count == 0, $"one undo takes it back");
        hand.Flat.Key(Key.Y, ctrl: true);
        ctx.Check(hand.On(at) && others.All(p => !hand.Shows(p, at)), $"and redo brings it to the same surface");
        hand.Flat.Key(Key.Z, ctrl: true);
    }

    private static void CheckLinked(TestContext ctx, PlaneHand hand, Vector2 at)
    {
        var bench = hand.Bench;
        var others = hand.Others(at);

        // Another place gets paint of its own first, which must not hide the linked stroke.
        var hit = hand.Hit(at)!.Value;
        var own = others[0].Target;
        hand.Ink(250, 250, 0, 24);
        hand.Document.Begin(bench.Pen.Brush(false));
        bench.Painting(hand.Document.Dab(own, hit.X, hit.Y));
        hand.Document.End();

        hand.Ink(200, 20, 90, 24);
        bench.Layers.Surface.Switch.ButtonPressed = true;
        hand.Hover(at);
        var outlined = bench.Plane.Outline;
        ctx.Check(outlined.Length > 0 && others.All(p => p.Pieces.SelectMany(c => c).Any(c => outlined.Any(o => o.DistanceTo(c) < 0.5f))), $"on, the {others.Count} places are outlined ({outlined.Length / 2} lines)");
        ctx.Check(!outlined.Any(o => others.SelectMany(p => p.Pieces).SelectMany(c => c).All(c => o.DistanceTo(c) > 0.5f)), $"and nothing else");
        hand.Click(at);
        ctx.Check(hand.On(at) && others.All(p => hand.Shows(p, at)), $"a stroke shows in every one, {own.Surface}'s own paint included ({string.Join(", ", others.Select(p => p.Target.Surface))})");
        ctx.Check(hand.Copies().SequenceEqual(new[] { own }), $"and gives no surface a copy");
        CheckKept(ctx, hand, at, others, linked: true);
        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(others.All(p => !hand.Shows(p, at)) && hand.Document.Pick(own, hit.X, hit.Y) is { Finished: (250, 250, 0) }, $"one undo takes all of it back and leaves {own.Surface} its own paint");
        hand.Flat.Key(Key.Y, ctrl: true);
        ctx.Check(hand.On(at) && others.All(p => hand.Shows(p, at)), $"and redo brings all of it");

        hand.Flat.Key(Key.G);
        hand.Ink(30, 30, 200, 24);
        bench.Pen.Tolerance = 255;
        hand.Click(at);
        ctx.Check(others.All(p => hand.Shows(p, at)), $"a fill goes to every place too");
        hand.Flat.Key(Key.Z, ctrl: true);
        hand.Flat.Key(Key.Z, ctrl: true);
        hand.Flat.Key(Key.Z, ctrl: true);
        hand.Flat.Key(Key.B);
        bench.Layers.Surface.Switch.ButtonPressed = false;
        ctx.Check(!hand.Document.CanUndo, $"each was one step");
    }

    // What a save and the recovery copy rebuild into, as the game would.
    private static void CheckKept(TestContext ctx, PlaneHand hand, Vector2 at, IReadOnlyList<PaintPlace> others, bool linked)
    {
        var editor = hand.Flat.Editor;
        string id = editor.Session!.Id, root = Path.Combine(ctx.ScratchDir, "paint-linked"), copy = Path.Combine(root, "recovery", id + ".zip");
        editor.Step((float)PaintSession.RestSeconds + 1f);
        ctx.Check(System.Threading.SpinWait.SpinUntil(() => File.Exists(copy), 20000), $"a rest writes the recovery copy");
        var recovered = new PaintRecovery(Path.GetDirectoryName(copy)!).Load(id);
        ctx.Check(editor.Save(), $"the job is saved");
        var hit = hand.Hit(at)!.Value;
        var grid = hand.Document.Finished(hit.Target!.Value);
        var patterns = PatternLibrary.Load(RofFiles.For(ctx.DataRoot));
        foreach (var (name, job) in new[] { ("the recovery copy", recovered), ("the saved job", new PaintJobStore(PaintJobs.FolderIn(root)).Load(id)) })
        {
            bool On(PaintTarget target)
            {
                var skin = PaintJobSkins.Skin(job, Devastator, target.Skin, target.Surface, patterns.Skin) ?? PaintJobSkins.Skin(job, Devastator, target.Skin, null, patterns.Skin)!;
                return skin.Tinted(skin.At(hit.X * skin.Width / grid.Width, hit.Y * skin.Height / grid.Height), job.Colors) == hand.Bench.Pen.Colour;
            }

            ctx.Check(On(hit.Target!.Value) && others.All(p => On(p.Target) == linked), $"{name} shows the stroke {(linked ? "in every place" : "on its surface alone")}");
        }
    }

    private static void CheckReset(TestContext ctx, PlaneHand hand, Vector2 at)
    {
        var picker = hand.Bench.Layers.Surface;
        hand.Step();
        ctx.Check(picker.Reset.Disabled, $"a surface without a copy has nothing to reset");
        hand.Ink(10, 200, 90, 24);
        hand.Click(at);
        hand.Click(at + new Vector2(10f, 0f));
        hand.Step();
        ctx.Check(!picker.Reset.Disabled, $"one with a copy has");
        picker.Reset.EmitSignal(BaseButton.SignalName.Pressed);
        hand.Step();
        ctx.Check(!hand.On(at) && hand.Copies().Count == 0 && picker.Reset.Disabled, $"Reset to Shared drops it");
        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(hand.On(at) && hand.Copies().Count == 1, $"one undo brings all of it back");
        hand.Flat.Key(Key.Y, ctrl: true);
        ctx.Check(hand.Copies().Count == 0, $"and redo drops it again");
        hand.Flat.Key(Key.Z, ctrl: true);
        hand.Flat.Key(Key.Z, ctrl: true);
        hand.Flat.Key(Key.Z, ctrl: true);
    }

    private static void CheckFlat(TestContext ctx, PlaneHand hand, Vector2 at)
    {
        var bench = hand.Bench;
        var picker = bench.Layers.Surface;
        var hit = hand.Hit(at)!.Value;
        var other = hand.Others(at)[0].Target;
        bench.Layers.Texture.ButtonPressed = true;
        bench.Texture.Canvas.Size = new Vector2(900f, 500f);
        int entry = Enumerable.Range(0, picker.List.ItemCount).First(i => picker.List.GetItemText(i) == PaintSurfacePicker.NameOf(other.Surface!));
        picker.List.EmitSignal(OptionButton.SignalName.ItemSelected, entry);
        hand.Step();
        ctx.Check(bench.Texture.Target == other, $"a pick in the list shows that surface on the flat view ({bench.Texture.Target})");
        bench.Plane.Frame.EmitSignal(Control.SignalName.MouseExited);
        picker.List.ShowPopup();
        picker.List.GetPopup().SetFocusedItem(entry == 1 ? 2 : 1);
        hand.Step();
        var first = bench.Plane.Outline;
        picker.List.GetPopup().SetFocusedItem(entry);
        hand.Step();
        ctx.Check(first.Length > 0 && bench.Plane.Outline.SequenceEqual(PaintOutline.On(bench.Plane.Faces!, other)) && !first.SequenceEqual(bench.Plane.Outline), $"the plane outlines each entry the open list points at");
        picker.List.GetPopup().Hide();
        hand.Step();
        ctx.Check(bench.Plane.Outline.Length == 0, $"and none once it is closed");
        var texel = new Vector2(hit.X + 0.5f, hit.Y + 0.5f);
        hand.Ink(10, 200, 90, 24);
        hand.Flat.Drag(texel, texel);
        ctx.Check(hand.Document.Pick(other, hit.X, hit.Y)?.Finished == bench.Pen.Colour && !hand.On(at) && hand.Copies().SequenceEqual(new[] { other }), $"the flat view paints the surface it shows, alone");
        hand.Flat.Key(Key.Z, ctrl: true);

        // Over the whole texture, only the surface's own texels take paint.
        hand.Ink(10, 200, 90, 2000);
        hand.Flat.Drag(new Vector2(512f, 512f), new Vector2(512f, 512f));
        var shown = bench.Plane.Faces!.Shown(other)!;
        int lost = 0, kept = 0;
        for (int y = 0; y < 1024; y++)
        {
            for (int x = 0; x < 1024; x++)
            {
                bool painted = hand.Document.Pick(other, x, y)?.Finished == bench.Pen.Colour, inside = shown.Area.Has(x, y) && shown.Row(x, y)[0] != 0;
                lost += painted && !inside ? 1 : 0;
                kept += painted && inside ? 1 : 0;
            }
        }

        ctx.Check(lost == 0 && kept > 1000, $"and takes no paint where the plane would not show it ({lost} texels, {kept} on the surface)");
        hand.Flat.Key(Key.Z, ctrl: true);

        picker.List.EmitSignal(OptionButton.SignalName.ItemSelected, 0);
        hand.Ink(200, 20, 90, 24);
        hand.Bench.Plane.Frame.EmitSignal(Control.SignalName.MouseExited);
        hand.Flat.Send(new InputEventMouseMotion { Position = bench.Texture.Framing.ToView(texel) });
        hand.Step();
        ctx.Check(picker.Linked && bench.Texture.Target == other with { Surface = null } && bench.Plane.Outline.Length > 0, $"All Places turns the switch on, shows the shared skin, and the plane outlines the places under the mouse");
        hand.Flat.Drag(texel, texel);
        ctx.Check(hand.On(at) && hand.Others(at).All(p => hand.Shows(p, at)) && hand.Copies().Count == 0, $"paint there shows in every place");
        bench.Texture.Canvas.EmitSignal(Control.SignalName.MouseExited);
        hand.Hover(at);
        ctx.Check(bench.Texture.Marked is { } mark && mark.At.DistanceTo(texel) < 1f, $"the mouse on the plane marks its place on the flat view ({bench.Texture.Marked})");
        hand.Flat.Key(Key.Z, ctrl: true);
        picker.Switch.ButtonPressed = false;
        hand.Step();
        ctx.Check(bench.Texture.Target == other && !hand.Document.CanUndo, $"and off, the surface is back");
    }

    private static void CheckNames(TestContext ctx)
    {
        string before = Lines.Language;
        try
        {
            foreach (string language in new[] { "en", "de", "ja" })
            {
                Lines.Use(language);
                var twins = new List<string>();
                int named = 0;
                foreach (var node in AirframeRegistry.Stock)
                {
                    var surfaces = PlaneSurfaces.For(ctx.Planes, ctx.Planes.FindByName(node.Node)!);
                    foreach (string texture in surfaces.Textures)
                    {
                        var names = (surfaces.Of(texture)?.Names ?? Array.Empty<string>()).Select(PaintSurfacePicker.NameOf).ToList();
                        named += names.Count;
                        twins.AddRange(names.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => $"{texture}: {g.Key}"));
                    }
                }

                ctx.Check(named > 200 && twins.Count == 0, $"{language}: {named} surfaces of the stock planes have a name of their own on their texture ({string.Join(", ", twins)})");
            }
        }
        finally
        {
            Lines.Use(before);
        }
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
        hand.Bench.Layers.Surface.Switch.ButtonPressed = true;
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
        ctx.Check(hand.On(to) && hand.Bench.Texture.Target == hand.Hit(from)!.Value.Target, $"a press on the flat view finishes the plane's stroke and paints the surface that began it ({hand.Bench.Texture.Target})");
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

        bench.Layers.Surface.Switch.ButtonPressed = true;
        hand.Step();
        ctx.Check(bench.Texture.Target is { Surface: null } && bench.Texture.Framing.Zoom == zoom, $"the linked places show the shared texture, at the zoom it had ({zoom:0.00}, {bench.Texture.Framing.Zoom:0.00})");
        layers.Texture.ButtonPressed = false;
    }

    private static byte[] Bytes(ImageTexture texture)
    {
        using var image = TextureUpload.ReadBack(texture);
        return image.GetData();
    }

    // The player's mouse on the 3D view. Points are the view's pixels.
    internal sealed class PlaneHand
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

        // A place on a wing's face that has others with its texels, and one surface around it.
        public Vector2 Shared()
        {
            var (_, to) = Seam();
            return Others(to).Count > 0 ? to : throw new InvalidOperationException($"nothing shares the texels of {Hit(to)?.Target}");
        }

        // The places that show the area under the brush, but for the one under the mouse.
        public IReadOnlyList<PaintPlace> Others(Vector2 at)
        {
            var hit = Hit(at)!.Value;
            return Bench.Plane.Faces!.Places(hit.Target!.Value.Skin, new PaintArea(hit.X - 2, hit.Y - 2, 4, 4), hit);
        }

        // Whether another place shows the pen's colour where it shows the texel under a point.
        public bool Shows(PaintPlace place, Vector2 at) => Hit(at) is { } hit && Document.Pick(place.Target, hit.X, hit.Y)?.Finished == Bench.Pen.Colour;

        // The mouse over the plane with no button down.
        public void Hover(Vector2 at)
        {
            Send(new InputEventMouseMotion { Position = at });
            Step();
        }

        public void Step() => Flat.Editor.Step(Dt);

        // The frames a way to a side takes.
        public void Swing()
        {
            for (float t = 0f; t < HangarPreviewCamera.SwingSeconds + Dt; t += Dt)
            {
                Step();
            }
        }

        // Turns the plane by the middle button.
        public void Turn(Vector2 by)
        {
            Send(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Middle, Position = View.Size / 2f, Relative = by });
            Step();
        }

        // A press on the labels of the sides, and the release there or elsewhere on them.
        public void Gizmo(Vector2 from, Vector2? to = null)
        {
            Bench.Plane.Gizmo!.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left, Pressed = true, Position = from });
            Bench.Plane.Gizmo.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = to ?? from });
        }

        // Clicks a side's label. The camera may already be there.
        public void Look(HangarPreviewSide side)
        {
            if (Bench.Plane.Gizmo!.Ends().FirstOrDefault(e => e.Side == side) is { Text: not null } end)
            {
                Gizmo(end.At);
            }

            Swing();
        }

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
