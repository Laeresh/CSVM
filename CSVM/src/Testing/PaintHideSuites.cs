using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Spec;
using CSVM.UI.Hangar;
using CSVM.UI.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Whole parts of the plane hidden in the paint editor's 3D view, driven by the mouse and the keys.</summary>
internal static class PaintHideSuites
{
    private const string Devastator = "player_pfighter";
    private const string Fury = "player_fury";

    [Suite("paint-hide",
        "the paint editor's Hide Part, Only This Part and Show All, by input events. A click takes a wing out of the drawn meshes with no undo "
        + "step. A stroke across its place paints what shows and not the wing, undo and redo reach paint on it, and new copies and "
        + "layers keep it hidden. The last part stays. A text on a hidden wing keeps its texels when it changes, a shape drawn "
        + "past the wing stays off it once that shows, and a text dragged off a hidden part lies on one that shows. Another plane starts whole")]
    internal static void Hide(TestContext ctx) => PaintToolSuites.Open(ctx, "paint-hide", 2, flat =>
    {
        var hand = new PaintPlaneSuites.PlaneHand(flat);
        hand.Look(HangarPreviewSide.Top);
        var (body, wing) = hand.Seam();
        CheckHide(ctx, hand, body, wing);
        CheckOnly(ctx, hand, body, wing);
        CheckItems(ctx, hand, body, wing);
        CheckSwitch(ctx, hand, wing);
    }, flat: false);

    /// <summary>The triangles of a model's drawn meshes, each place once.</summary>
    internal static int Triangles(Node3D model)
    {
        var places = new HashSet<(Vector3, Vector3, Vector3, ulong)>();
        foreach (var mesh in model.FindChildren("mesh", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Where(m => m.Mesh != null))
        {
            var faces = mesh.Mesh.GetFaces();
            for (int i = 0; i + 2 < faces.Length; i += 3)
            {
                places.Add((faces[i], faces[i + 1], faces[i + 2], mesh.GetInstanceId()));
            }
        }

        return places.Count;
    }

    private static void CheckHide(TestContext ctx, PaintPlaneSuites.PlaneHand hand, Vector2 body, Vector2 wing)
    {
        var bench = hand.Bench;
        var (hide, only, all) = Buttons(bench);
        ctx.Same(10L, bench.Plane.Faces!.Parts.Count, $"the Devastator's parts, without blades and crew,");
        ctx.Check(!hide.Disabled && !only.Disabled && all.Disabled, $"both tools are ready, and Show All waits for something hidden");

        hand.Ink(250, 20, 30, 12);
        hand.Flat.Key(Key.B);
        hand.Drag(wing, wing);
        var (whole, on, open) = (bench.Plane.Faces, hand.Hit(wing)!.Value.Target!.Value, bench.Wanted);
        int drawn = Triangles(bench.Plane.Stage!.Model!), steps = hand.Document.Targets.Count();
        hand.Flat.Key(Key.H);
        hand.Click(wing);
        hand.Step();
        int part = whole!.HidePartUnder(hand.View, wing)!.Value, left = Triangles(bench.Plane.Stage.Model!), gone = bench.Plane.Faces!.HiddenTriangles()!.Count(h => h);
        ctx.Check(bench.Tools.Tool is PaintPartTool && bench.Plane.Faces.HidesSome && bench.Plane.Faces.HidePartUnder(hand.View, wing) != part, $"a click hides the wing (part {part})");
        ctx.Check(left < drawn && drawn - left <= gone && drawn - left > gone * 9 / 10, $"and takes its triangles out of the meshes ({drawn} to {left}, {gone} of its own)");
        ctx.Check(!all.Disabled && bench.Wanted == open && hand.Document.Targets.Count() == steps, $"Show All is ready, and the picked area stays");

        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(!hand.Document.Targets.Contains(on) && !hand.Document.CanUndo, $"an undo takes back the stroke on the hidden wing, for hiding is no step");
        hand.Flat.Key(Key.Y, ctrl: true);
        ctx.Check(hand.Document.Targets.Contains(on) && bench.Plane.Faces.HidesSome, $"a redo brings it back, and the wing stays hidden");
        hand.Flat.Key(Key.Z, ctrl: true);

        hand.Flat.Key(Key.B);
        hand.Drag(body, wing);
        ctx.Check(hand.On(body) && hand.Copies().Count > 0 && hand.Copies().All(t => whole.Faces.Any(f => f.Own?.Target == t && !bench.Plane.Faces.IsHidden(f))), $"a stroke across its place paints what shows ({string.Join(", ", hand.Copies())})");
        ctx.Check(Triangles(bench.Plane.Stage.Model!) == left, $"and new copies leave the wing hidden");
        bench.Repaint();
        ctx.Check(Triangles(bench.Plane.Stage.Model!) == left, $"as does painting the whole plane anew");

        Press(all);
        hand.Step();
        ctx.Check(bench.Plane.Faces == whole && Triangles(bench.Plane.Stage.Model!) == drawn && all.Disabled, $"Show All brings every triangle back");
        ctx.Check(!hand.On(wing) && !hand.Document.Targets.Contains(on) && hand.On(body), $"and the wing took nothing");

        bench.Layers.Surface.Switch.ButtonPressed = true;
        hand.Flat.Key(Key.H);
        hand.Click(wing);
        hand.Flat.Key(Key.B);
        hand.Drag(body, body);
        Press(all);
        ctx.Check(hand.Document.Targets.Any(t => t.Surface == null && hand.Document.Pick(t, hand.Hit(body)!.Value.X, hand.Hit(body)!.Value.Y) != null), $"with the places linked the shared texture takes it");
        bench.Layers.Surface.Switch.ButtonPressed = false;
        hand.Flat.Key(Key.Z, ctrl: true);
    }

    private static void CheckOnly(TestContext ctx, PaintPlaneSuites.PlaneHand hand, Vector2 body, Vector2 wing)
    {
        var plane = hand.Bench.Plane;
        hand.Flat.Key(Key.K);
        hand.Click(body);
        ctx.Check(hand.Hit(body) != null && hand.Hit(wing) == null, $"Only This Part leaves the fuselage alone");
        var only = plane.Faces;
        hand.Flat.Key(Key.H);
        hand.Click(body);
        ctx.Check(plane.Faces == only && hand.Hit(body) != null, $"which a click does not hide, for it is the last");
        Press(Buttons(hand.Bench).All);
        ctx.Check(hand.Hit(wing) != null, $"and Show All brings the rest");
    }

    private static void CheckItems(TestContext ctx, PaintPlaneSuites.PlaneHand hand, Vector2 body, Vector2 wing)
    {
        var bench = hand.Bench;
        var items = bench.ItemHand;
        var whole = bench.Plane.Faces!;
        int part = whole.HidePartUnder(hand.View, wing)!.Value;
        bool Reaches() => PaintStamp.Draw(items.Placing!, whole, default).Keys.Any(t => whole.Faces.Any(f => f.Own?.Target == t) && whole.Faces.Where(f => f.Own?.Target == t).All(f => whole.Without(part).IsHidden(f)));
        int Covered() => PaintStamp.Draw(items.Placing!, bench.Plane.Faces, default).Values.Sum(m => m.Amounts.Count(a => a > 0));

        Press(bench.Items.Text);
        bench.Settle();
        hand.Drag(items.Placing!.At, wing);
        int before = Covered();
        hand.Flat.Key(Key.H);
        hand.Click(wing);
        ctx.Check(before > 0 && Reaches() && items.Picked != null && !bench.Plane.Faces!.HidesSome, $"a click on a picked text is the text's ({before} texels)");
        bench.Plane.HidePart(wing);
        bench.Pen.Strength = 60;
        hand.Flat.Editor.Step(0.3);
        bench.Settle();
        ctx.Check(items.Placing.Strength == 60 && Covered() == before, $"which keeps all its {before} texels when it changes ({Covered()})");
        hand.Drag(items.Placing.At, body);
        ctx.Check(Covered() > 0 && !Reaches(), $"dragged to the fuselage it lies there ({Covered()} texels)");
        items.Delete();

        hand.Flat.Key(Key.R);
        hand.Drag(body, wing);
        var placed = items.Placing!;
        int past = Covered();
        Press(Buttons(bench).All);
        ctx.Check(past > 0 && !Reaches() && Covered() == past, $"a rectangle drawn past the wing stays off it once that shows ({past} texels)");
        hand.Drag(placed.At, placed.At + new Vector2(6f, 4f));
        ctx.Check(items.Placing != placed && Covered() > 0 && !Reaches(), $"and when it moves");
        ctx.Check(hand.Flat.Editor.Save(), $"the job is saved");
        var saved = PaintPlacing.Read(new PaintJobStore(PaintJobs.Current.Folder!).Load(hand.Flat.Editor.Session!.Id).Planes[Devastator].Items[^1]);
        ctx.Check(saved is { Behind.Count: 1 } && !PaintStamp.Draw(saved, whole, default).Keys.Any(t => t == whole.Pick(hand.View, wing)!.Value.Target), $"and as a save has it");
        items.Delete();
    }

    private static void CheckSwitch(TestContext ctx, PaintPlaneSuites.PlaneHand hand, Vector2 wing)
    {
        var (bench, session) = (hand.Bench, hand.Flat.Editor.Session!);
        hand.Flat.Key(Key.H);
        hand.Click(wing);
        bool hid = bench.Plane.Faces!.HidesSome;
        session.Job.Planes[Fury] = new PaintJobPlane { Base = "FORTUNE" };
        session.Open(Fury);
        bench.Show(session);
        hand.Step();
        ctx.Check(hid && bench.Plane.Faces is { HidesSome: false, Parts.Count: > 4 } && Buttons(bench).All.Disabled, $"the next plane shows whole");
        session.Open(Devastator);
        bench.Show(session);
        ctx.Check(bench.Plane.Faces is { HidesSome: false }, $"and so does the first one after it");
    }

    private static (Button Hide, Button Only, Button All) Buttons(PaintWorkbench bench) =>
        bench.Plane.Corner.GetChildren().OfType<Button>().ToArray() is [var hide, var only, var all] ? (hide, only, all) : throw new InvalidOperationException("no buttons");

    private static void Press(Button button) => button.EmitSignal(BaseButton.SignalName.Pressed);
}
