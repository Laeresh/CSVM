using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using CSVM.Mech3.Paint;
using CSVM.UI.Hangar;
using CSVM.UI.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>What keeps paint off places it would reach, driven by the mouse and the keys. That is the outline of the polygon
/// tool, and the one part of the plane an image or a text lies on.</summary>
internal static class PaintPolygonSuites
{
    private const string Devastator = "player_pfighter";
    private const string Edge = "dev_wingedge";
    private const float Dt = 1f / 60f;

    [Suite("paint-polygon",
        "the paint editor's polygon tool, by input events: clicked points stay on the plane as it turns, and a drag, Backspace, Ctrl+Z, "
        + "Escape, Enter and a click on the first point do what they say. Enter then fills it with an ink just clicked. The closed outline, across fuselage and wing, fills in one "
        + "undo step to its edge, on the flat view too, and keeps the brush, the eraser, the shapes and an image inside. The image "
        + "moves within its cut and comes back from a save with it. Straight from the left it works through the long lens")]
    internal static void Polygon(TestContext ctx) => PaintToolSuites.Open(ctx, "paint-polygon", 2, flat =>
    {
        var hand = new PaintPlaneSuites.PlaneHand(flat);
        CheckPoints(ctx, hand, Corners(hand));
        CheckEnter(ctx, hand, Corners(hand));
        CheckInside(ctx, hand, Corners(hand));
        CheckFlat(ctx, hand);
        CheckCut(ctx, hand);
        CheckSide(ctx, hand);
    }, flat: false);

    [Suite("paint-part",
        "a text placed on the fuselage from the left leaves the wing before it clean and is whole on the fuselage behind it. A "
        + "switch lets it cover all it meets and back again. Dragged onto a wing it lies on that wing, and a save keeps the choice")]
    internal static void OnePart(TestContext ctx) => PaintToolSuites.Open(ctx, "paint-part", 2, flat =>
    {
        var hand = new PaintPlaneSuites.PlaneHand(flat);
        var bench = hand.Bench;
        hand.Look(HangarPreviewSide.Left);
        hand.Ink(250, 240, 20, 12);
        Press(bench.Items.Text);
        bench.Settle();
        hand.Step();
        ctx.Check(bench.ItemHand.Placing is { OnePart: true } && bench.Items.AllParts is { Visible: true, ButtonPressed: false }, $"a text starts on one part");
        var body = Covered(hand);
        int own = bench.Plane.Faces!.PartUnder(hand.View, bench.ItemHand.Placing!.At)!.Value;
        ctx.Check(body.Keys.SequenceEqual(new[] { own }), $"the one under its middle, which is the fuselage (parts {string.Join(", ", body.Keys)} of {own})");

        bench.Items.AllParts.ButtonPressed = true;
        hand.Flat.Editor.Step(0.3);
        bench.Settle();
        var all = Covered(hand);
        ctx.Check(all.Count > 1 && all.ContainsKey(own) && all[own] < body[own], $"with the switch it covers {all.Count} parts, and less of the fuselage ({all.GetValueOrDefault(own)} of {body[own]} texels)");
        bench.Items.AllParts.ButtonPressed = false;
        hand.Flat.Editor.Step(0.3);
        bench.Settle();
        ctx.Check(Covered(hand).SequenceEqual(body), $"and without it the same as before");

        ctx.Check(hand.Flat.Editor.Save(), $"the job is saved");
        var back = PaintPlacing.Read(Saved(hand));
        ctx.Check(back is { OnePart: true } && back with { Image = null } == bench.ItemHand.Placing! with { Image = null }, $"and the item comes back on one part");

        hand.Look(HangarPreviewSide.Top);
        var at = bench.ItemHand.Placing!.At;
        Press(bench.Items.Text);
        bench.Settle();
        var wing = hand.Seam().To;
        int onto = bench.Plane.Faces.PartUnder(hand.View, wing)!.Value;
        hand.Drag(bench.ItemHand.Placing!.At, wing);
        var moved = Covered(hand);
        ctx.Check(onto != own && moved.Keys.SequenceEqual(new[] { onto }), $"another one dragged onto the wing lies there alone (parts {string.Join(", ", moved.Keys)} of {onto})");
    }, flat: false);

    // Four places around the way from the fuselage onto the wing, in order.
    internal static Vector2[] Corners(PaintPlaneSuites.PlaneHand hand)
    {
        var (start, to) = hand.Seam();
        var across = (to - start).Normalized().Orthogonal();
        string body = hand.Hit(start)!.Value.Target!.Value.Skin;
        for (float wide = 40f; wide > 7f; wide -= 1f)
        {
            for (float t = 0f; t < 0.9f; t += 0.05f)
            {
                var from = start.Lerp(to, t);
                var corners = new[] { from + (across * wide), to + (across * wide), to - (across * wide), from - (across * wide) };
                if (hand.Hit(from)?.Target?.Skin == body && corners.All(c => hand.Hit(c)?.Target != null))
                {
                    return corners;
                }
            }
        }

        throw new InvalidOperationException("no outline on the plane");
    }

    // Sets an outline by mouse and closes it on its first point.
    internal static void Outline(PaintPlaneSuites.PlaneHand hand, Vector2[] corners)
    {
        if (hand.Bench.Selection.Points.Count > 0)
        {
            hand.Flat.Key(Key.Escape);
        }

        hand.Flat.Key(Key.P);
        foreach (var corner in corners.Append(corners[0]))
        {
            hand.Click(corner);
        }
    }

    private static void Press(Button button) => button.EmitSignal(BaseButton.SignalName.Pressed);

    private static PaintItem Saved(PaintPlaneSuites.PlaneHand hand) =>
        new PaintJobStore(PaintJobs.Current.Folder!).Load(hand.Flat.Editor.Session!.Id).Planes[Devastator].Items[^1];

    // The texels the picked item covers on each part.
    private static SortedDictionary<int, int> Covered(PaintPlaneSuites.PlaneHand hand)
    {
        var plane = hand.Bench.Plane.Faces!;
        var found = new SortedDictionary<int, int>();
        foreach (var (target, mask) in PaintStamp.Draw(hand.Bench.ItemHand.Placing!, plane, default))
        {
            foreach (int part in plane.Faces.Where(f => f.Own?.Target == target).Select(f => f.Part).Distinct())
            {
                // A surface of several parts counts for the one that holds most of it.
                if (plane.Faces.Where(f => f.Own?.Target == target).GroupBy(f => f.Part).MaxBy(g => g.Count())!.Key == part)
                {
                    found[part] = found.GetValueOrDefault(part) + mask.Amounts.Count(a => a > 0);
                }
            }
        }

        return found;
    }

    private static void CheckPoints(TestContext ctx, PaintPlaneSuites.PlaneHand hand, Vector2[] corners)
    {
        var area = hand.Bench.Selection;
        hand.Click(corners[0]);
        ctx.Check(hand.Document.CanUndo && area.Points.Count == 0, $"the brush sets no point");
        hand.Flat.Key(Key.P);
        hand.Click(new Vector2(2f, 2f));
        ctx.Check(area.Points.Count == 0, $"nor does a click beside the plane");
        foreach (var corner in corners)
        {
            hand.Click(corner);
        }

        var places = area.Points.ToArray();
        ctx.Check(places.Length == 4 && !area.Closed && Enumerable.Range(0, 4).All(i => hand.Hit(corners[i])!.Value.At.DistanceTo(places[i]) < 1e-3f), $"each click sets a point on the plane ({places.Length})");
        Wait(hand, () => area.Shown);
        ctx.Check(area.Shown, $"and the area they hold shows before it is closed");

        hand.Turn(new Vector2(30f, 12f));
        var shown = places.Select(p => hand.View.Project(p)!.Value).ToArray();
        ctx.Check(area.Points.SequenceEqual(places) && shown.Zip(corners).All(p => p.First.DistanceTo(p.Second) > 1f), $"they stay on the plane as it turns");
        int near = Enumerable.Range(0, 4).First(i => hand.Hit(shown[i]) is { } hit && hit.At.DistanceTo(places[i]) < 0.01f);
        hand.Press(shown[near]);
        hand.Move(shown[near] + new Vector2(4f, 3f));
        bool moved = area.Points[near] != places[near];
        hand.Flat.Key(Key.Escape);
        hand.Release(shown[near]);
        ctx.Check(moved && area.Points.SequenceEqual(places), $"Escape in a drag puts the point back");
        hand.Drag(shown[near], shown[near] + new Vector2(5f, 3f));
        ctx.Check(area.Points.Count == 4 && hand.View.Project(area.Points[near])!.Value.DistanceTo(shown[near] + new Vector2(5f, 3f)) < 0.5f, $"and a drag moves it along");

        hand.Flat.Key(Key.Backspace);
        ctx.Check(area.Points.Count == 3, $"Backspace takes the last point");
        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(area.Points.Count == 2 && hand.Document.CanUndo, $"and so does Ctrl+Z, with the stroke before untouched");
        hand.Flat.Key(Key.Enter);
        ctx.Check(!area.Closed, $"two points do not close");
        hand.Flat.Key(Key.Escape);
        ctx.Check(area.Points.Count == 0 && hand.Flat.Editor.Dialog == null, $"Escape clears all");
        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(!hand.Document.CanUndo, $"and with no point left Ctrl+Z is the paint's again");

        corners = Corners(hand);
        Outline(hand, corners);
        ctx.Check(area is { Closed: true, Points.Count: 4 } && !hand.Document.CanUndo, $"a click on the first point closes the outline, and no point is an undo step");
        hand.Click(corners[0].Lerp(corners[2], 0.5f));
        ctx.Check(area is { Closed: true, Points.Count: 4 }, $"a click inside then changes nothing");
        hand.Flat.Key(Key.Backspace);
        bool open = !area.Closed && area.Points.Count == 4;
        hand.Flat.Key(Key.Enter);
        ctx.Check(open && area.Closed, $"Backspace opens it and Enter closes it");
    }

    private static void CheckEnter(TestContext ctx, PaintPlaneSuites.PlaneHand hand, Vector2[] corners)
    {
        var bench = hand.Bench;
        Outline(hand, corners);
        hand.Ink(40, 200, 60, 12);
        var ink = bench.Layers.FindChildren("*", "Button", owned: false).OfType<Button>().First(b => b.Text == Lines.Text("paint.free_paint"));
        ink.GrabFocus();
        Press(ink);
        hand.Flat.Key(Key.Enter);
        bench.Settle();
        hand.Step();
        var (inside, bare, beyond) = Count(hand, bench.Selection.Clip(hand.View)!);
        ctx.Check(inside > 20 && bare == 0 && beyond == 0, $"with an ink just clicked, Enter fills the closed outline and no more ({inside} in, {bare} bare, {beyond} out)");
        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(!hand.Document.CanUndo && bench.Selection.Closed, $"as one undo step, and the outline stays");
    }

    // Counts the places of the view that show the pen's colour, well inside and well outside the outline. The wings' edge repeats
    // its texture, so a texel of it shows in several places.
    private static (int In, int Bare, int Out) Count(PaintPlaneSuites.PlaneHand hand, PaintClip clip)
    {
        var (inside, bare, beyond) = (0, 0, 0);
        for (float y = 1f; y < hand.View.Size.Y; y += 6f)
        {
            for (float x = 1f; x < hand.View.Size.X; x += 6f)
            {
                var at = new Vector2(x, y);
                bool has = clip.Has(at);
                if (hand.Hit(at)?.Target is not { Skin: not Edge } || Enumerable.Range(0, 8).Any(i => clip.Has(at + (Vector2.Right * 7f).Rotated(i * Mathf.Pi / 4f)) != has))
                {
                    continue;
                }

                bool on = hand.On(at);
                (inside, bare, beyond) = (inside + (has && on ? 1 : 0), bare + (has && !on ? 1 : 0), beyond + (!has && on ? 1 : 0));
            }
        }

        return (inside, bare, beyond);
    }

    private static void CheckInside(TestContext ctx, PaintPlaneSuites.PlaneHand hand, Vector2[] corners)
    {
        var bench = hand.Bench;
        var clip = bench.Selection.Clip(hand.View)!;
        Vector2 middle = corners[0].Lerp(corners[2], 0.5f), way = (corners[1] - corners[0]).Normalized();
        hand.Ink(10, 200, 90, 24);
        hand.Flat.Key(Key.G);
        hand.Click(corners[0] - (way * 40f));
        ctx.Check(!hand.Document.CanUndo, $"a fill beside the outline does nothing");
        hand.Click(middle);
        var (inside, bare, beyond) = Count(hand, clip);

        // A texel of the fuselage can have its middle behind the wing and show beside it.
        ctx.Check(inside > 250 && bare <= 2 && beyond == 0 && hand.Copies().Select(c => c.Skin).Distinct().Count() > 1, $"a fill takes all of it across {string.Join(", ", hand.Copies().Select(c => $"{c.Skin}/{c.Surface}"))} ({inside} places, {bare} bare, {beyond} outside)");
        var painted = hand.Copies();
        var filled = bench.Plane.Faces!;
        int behind = painted.Sum(t => Enumerable.Range(0, hand.Document.Finished(t).Width * hand.Document.Finished(t).Height / 16)
            .Count(i => Texel(hand, t, i * 16) == bench.Pen.Colour && clip.Cover(filled, false).TryGetValue(t, out var mask) && !Holds(mask, hand.Document.Finished(t).Width, i * 16)));
        ctx.Check(behind == 0, $"and no texel that did not show there ({behind})");

        hand.Ink(200, 20, 90, 200);
        hand.Flat.Key(Key.B);
        hand.Drag(corners[0] - (way * 60f), corners[1] + (way * 60f));
        (inside, _, beyond) = Count(hand, clip);
        ctx.Check(inside > 50 && beyond == 0, $"a broad stroke stays inside ({inside} places, {beyond} outside)");
        hand.Ink(90, 90, 250, 12);
        hand.Flat.Key(Key.R);
        bench.Pen.Filled = true;
        hand.Drag(middle - new Vector2(150f, 150f), middle + new Vector2(150f, 150f));
        (inside, bare, beyond) = Count(hand, clip);
        ctx.Check(inside > 250 && bare <= 2 && beyond == 0 && hand.Document.Items.Count == 1, $"so does a rectangle far over it ({inside} places, {bare} bare, {beyond} outside)");
        hand.Flat.Key(Key.Z, ctrl: true);
        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(bench.Selection.Closed && Count(hand, clip).In == 0, $"an undo leaves the outline alone");

        // The eraser takes the fill off inside the outline alone.
        hand.Ink(10, 200, 90, 24);
        hand.Flat.Key(Key.Escape);
        hand.Flat.Key(Key.B);
        hand.Drag(corners[0] - (way * 60f), corners[1] + (way * 60f));
        Outline(hand, corners);
        clip = bench.Selection.Clip(hand.View)!;
        int around = Count(hand, clip).Out;
        hand.Ink(10, 200, 90, 400);
        hand.Flat.Key(Key.E);
        hand.Drag(corners[0].Lerp(corners[3], 0.5f), corners[1].Lerp(corners[2], 0.5f));
        (inside, _, beyond) = Count(hand, clip);
        ctx.Check(inside == 0 && beyond == around && around > 5, $"the eraser clears the inside and leaves the {around} places outside ({inside}, {beyond})");
        hand.Flat.Key(Key.Escape);
        hand.Ink(10, 200, 90, 24);
        hand.Flat.Key(Key.B);
        hand.Click(corners[0] - (way * 40f));
        ctx.Check(hand.On(corners[0] - (way * 40f)) || hand.Hit(corners[0] - (way * 40f)) == null, $"Escape clears the outline with any tool, and the brush paints all over again");
        while (hand.Document.CanUndo)
        {
            hand.Flat.Key(Key.Z, ctrl: true);
        }
    }

    private static (byte, byte, byte)? Texel(PaintPlaneSuites.PlaneHand hand, PaintTarget target, int at) =>
        hand.Document.Pick(target, at % hand.Document.Finished(target).Width, at / hand.Document.Finished(target).Width)?.Finished;

    private static bool Holds(PaintMask mask, int width, int at) => mask.Area.Has(at % width, at / width) && mask.Row(at % width, at / width)[0] > 0;

    private static void CheckFlat(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var (bench, flat) = (hand.Bench, hand.Flat);
        bench.Layers.Texture.ButtonPressed = true;
        hand.Step();
        var corners = Corners(hand);
        Outline(hand, corners);
        var at = corners[1].Lerp(corners[3], 0.2f);
        var hit = hand.Hit(at)!.Value;
        var target = hit.Target!.Value;
        bench.Open(target);
        hand.Step();
        Wait(hand, () => bench.Selection is { Shown: true, ShownFlat: true });
        ctx.Check(bench.Selection.ShownFlat && bench.Texture.Target == target, $"the flat view shows the area on {target.Skin}/{target.Surface}");
        var mask = bench.Selection.Clip(hand.View)!.Cover(bench.Plane.Faces!, false)[target];
        var skin = hand.Document.Finished(target);
        int Out() => Enumerable.Range(0, skin.Width * skin.Height).Count(i => Texel(hand, target, i) == bench.Pen.Colour && !Holds(mask, skin.Width, i));
        hand.Ink(10, 200, 90, 400);
        flat.Key(Key.B);
        var texel = new Vector2(hit.X + 0.5f, hit.Y + 0.5f);
        flat.Drag(texel, texel);
        ctx.Check(hand.On(at) && Out() == 0, $"a broad brush there stays in it ({Out()} texels outside)");
        hand.Ink(200, 20, 90, 4);
        flat.Key(Key.G);
        flat.Drag(texel, texel);
        ctx.Check(hand.On(at) && Out() == 0 && Enumerable.Range(0, skin.Width * skin.Height).Where(i => mask.Area.Has(i % skin.Width, i / skin.Width) && mask.Row(i % skin.Width, i / skin.Width)[0] == 255).All(i => Texel(hand, target, i) == bench.Pen.Colour), $"and a fill takes all of it on that texture");
        flat.Key(Key.Z, ctrl: true);
        flat.Key(Key.Z, ctrl: true);
        flat.Key(Key.P);
        flat.Drag(texel, texel);
        ctx.Check(bench.Selection.Closed && !hand.Document.CanUndo, $"the polygon tool does nothing there");
        bench.Layers.Texture.ButtonPressed = false;
        hand.Step();
    }

    private static void CheckCut(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var (bench, editor) = (hand.Bench, hand.Flat.Editor);
        var corners = Corners(hand);
        Outline(hand, corners);
        var clip = bench.Selection.Clip(hand.View)!;
        hand.Ink(250, 10, 10, 24);
        bench.Clipboard = () => Image.CreateFromData(8, 8, false, Image.Format.Rgba8, Enumerable.Repeat(new byte[] { 250, 10, 10, 255 }, 64).SelectMany(p => p).ToArray());
        hand.Click(corners[0].Lerp(corners[2], 0.5f));
        hand.Flat.Key(Key.V, ctrl: true);
        bench.Settle();
        hand.Step();
        var placed = bench.ItemHand.Placing;
        ctx.Check(placed is { Clip: not null, OnePart: false } && clip.Has(placed.At) && bench.Items.AllParts.ButtonPressed, $"a pasted picture comes into the outline ({placed?.At})");
        var size = placed!.Size;
        hand.Drag(placed.Corners()[2], placed.At + ((placed.Corners()[2] - placed.At) * 3f));
        var (inside, bare, beyond) = Count(hand, clip);
        ctx.Check(bench.ItemHand.Placing!.Size.X > size.X * 1.5f && inside > 50 && beyond == 0, $"grown past it, it is cut at it ({inside} places, {bare} bare, {beyond} outside)");
        var by = (corners[1] - corners[0]) * 0.3f;
        hand.Drag(bench.ItemHand.Placing.At, bench.ItemHand.Placing.At + by);
        var after = Count(hand, clip);
        ctx.Check(after.In > 50 && after.Out == 0 && bench.ItemHand.Placing.Clip!.Outline.SequenceEqual(clip.Outline), $"a move leaves the cut where it is ({after.In} places, {after.Out} outside)");

        // The outline is gone, the item keeps its cut.
        hand.Flat.Key(Key.Escape);
        hand.Flat.Key(Key.Escape);
        ctx.Check(bench.Selection.Points.Count == 0 && Count(hand, clip).Equals(after), $"also once the outline is cleared");
        ctx.Check(editor.Save(), $"the job is saved");
        var back = PaintPlacing.Read(Saved(hand));
        ctx.Check(back?.Clip is { } kept && kept.View == clip.View && kept.Outline.SequenceEqual(clip.Outline), $"and the item comes back with its cut");
        var again = PaintStamp.Draw(back!, bench.Plane.Faces, default);
        ctx.Check(hand.Document.Items[^1].Drawn.Count == again.Count && again.All(m => m.Value.Amounts.Any(a => a > 0)), $"to cover the same {again.Count} surfaces");
        while (hand.Document.CanUndo)
        {
            hand.Flat.Key(Key.Z, ctrl: true);
        }
    }

    private static void CheckSide(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        hand.Look(HangarPreviewSide.Left);
        var middle = hand.View.Size / 2f;
        var corners = new[] { new Vector2(-60f, -18f), new Vector2(60f, -18f), new Vector2(60f, 18f), new Vector2(-60f, 18f) }.Select(c => middle + c).ToArray();
        Outline(hand, corners);
        ctx.Check(hand.Bench.Selection.Closed, $"an outline is set from the left");
        Wait(hand, () => hand.Bench.Selection.Shown);
        hand.Ink(10, 200, 90, 24);
        hand.Flat.Key(Key.G);
        hand.Click(middle);
        var (inside, bare, beyond) = Count(hand, hand.Bench.Selection.Clip(hand.View)!);
        ctx.Check(hand.Bench.Selection.Shown && inside > 50 && bare == 0 && beyond == 0, $"and fills to its edge ({inside} places, {bare} bare, {beyond} outside)");
    }

    private static void Wait(PaintPlaneSuites.PlaneHand hand, Func<bool> until)
    {
        hand.Step();
        for (int i = 0; i < 3000 && !until(); i++)
        {
            Thread.Sleep(1);
            hand.Flat.Editor.Step(Dt);
        }
    }
}
