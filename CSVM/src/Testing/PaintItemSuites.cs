using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.UI.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The paint editor's placed items, driven by the mouse and the keys on the plane alone and on the flat view. The pictures are the suite's own, and it never reads the clipboard.</summary>
internal static class PaintItemSuites
{
    private const string Suite = "paint-items";
    private const string Devastator = "player_pfighter";
    private static readonly Vector2 Middle = new(450f, 300f);

    [Suite(Suite,
        "images, texts and shapes placed in the paint editor stay items: the mouse moves, turns, resizes and mirrors one by its handles "
        + "across fuselage and wing, with Shift in its proportions, the list mirrors, reorders, duplicates, deletes and "
        + "flattens, and each is one undo step whose undo and redo give the same texels. Flattening changes none. A save, the recovery copy and the flown job keep the drawing "
        + "without the font. A text's texture picked at 8x is drawn again on the finer grid. A dropped or pasted picture comes in, and a damaged or huge one is refused")]
    internal static void Items(TestContext ctx) => PaintToolSuites.Open(ctx, Suite, 2, flat =>
    {
        var hand = new PaintPlaneSuites.PlaneHand(flat);
        string root = Path.Combine(ctx.ScratchDir, Suite), file = Path.Combine(root, "holiday-in-secret.png");
        File.WriteAllBytes(file, PngWriter.EncodeRgba(64, 32, Halves(64, 32)));
        CheckImage(ctx, hand, file);
        CheckMirrored(ctx, hand);
        CheckText(ctx, hand);
        CheckFiner(ctx, hand);
        CheckList(ctx, hand);
        CheckKept(ctx, hand, root);
        CheckRefused(ctx, hand, root, file);
        CheckLinked(ctx, hand);
        CheckFlat(ctx, hand);
    }, flat: false);

    private static byte[] Halves(int width, int height) =>
        Enumerable.Range(0, width * height).SelectMany(i => i % width < width / 2 ? new byte[] { 250, 10, 10, 255 } : new byte[] { 10, 10, 250, 255 }).ToArray();

    // All that the plane shows, in one value, or what some surfaces show.
    private static string Look(PaintPlaneSuites.PlaneHand hand, PaintTarget[]? on = null)
    {
        hand.Bench.Settle();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var target in on ?? hand.Document.Targets)
        {
            var skin = hand.Document.Finished(target);
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(target.ToString()));
            foreach (byte[] part in new[] { skin.Shading, skin.Slot1, skin.Slot2, skin.Slot3, skin.HasOverlay ? skin.Overlay! : Array.Empty<byte>() })
            {
                hash.AppendData(part);
            }
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    // Picks a row of the item list, the topmost item first, as the list stands a frame later.
    private static void Pick(PaintPlaneSuites.PlaneHand hand, int row)
    {
        hand.Step();
        hand.Bench.Items.List.EmitSignal(ItemList.SignalName.ItemSelected, row);
        hand.Step();
    }

    private static void Press(Button button) => button.EmitSignal(BaseButton.SignalName.Pressed);

    // One change of an item: it alters the plane, is one step, and undo and redo lead to the same texels.
    private static void Step(TestContext ctx, PaintPlaneSuites.PlaneHand hand, string what, Action change, bool seen = true)
    {
        string before = Look(hand);
        var items = hand.Document.Items;
        change();
        string after = Look(hand);
        hand.Bench.GetViewport().GuiReleaseFocus();
        var now = hand.Document.Items;
        ctx.Check(now != items && before != after == seen, $"{what} {(seen ? "shows" : "changes no texel")} ({items.Count} items, then {now.Count})");
        hand.Flat.Key(Key.Z, ctrl: true);
        bool back = Look(hand) == before && hand.Document.Items == items;
        hand.Flat.Key(Key.Y, ctrl: true);
        ctx.Check(back && Look(hand) == after && hand.Document.Items == now, $"and one undo and one redo lead back and forth");
    }

    private static void CheckImage(TestContext ctx, PaintPlaneSuites.PlaneHand hand, string file)
    {
        var bench = hand.Bench;
        var items = bench.ItemHand;
        var (from, to) = hand.Seam();
        Step(ctx, hand, "an image", () => hand.Bench.GetWindow().EmitSignal(Window.SignalName.FilesDropped, new[] { file }));
        hand.Flat.Key(Key.Z, ctrl: true);
        ctx.Check(items.Picked == null, $"an undone item is not picked any more");
        hand.Flat.Key(Key.Y, ctrl: true);
        Pick(hand, 0);
        ctx.Check(items.Placing is { Kind: PaintItemKind.Image } placed && placed.At.DistanceTo(Middle) < 1f && hand.Bench.Items.List.ItemCount == 1, $"the list picks it, in the middle of the view");

        // This one lies across fuselage and wing.
        bench.Items.AllParts.ButtonPressed = true;
        hand.Flat.Editor.Step(0.3);
        bench.Settle();
        ctx.Check(items.Placing is { OnePart: false }, $"the switch lets it cover all parts");
        Step(ctx, hand, "a move onto the seam", () => hand.Drag(items.Placing!.At, (from + to) / 2f));
        Step(ctx, hand, "a resize", () =>
        {
            var corners = items.Placing!.Corners();
            hand.Drag(corners[2], items.Placing.At + ((corners[2] - items.Placing.At) * 0.6f));
        });
        var way = to - from;
        Step(ctx, hand, "a turn", () =>
        {
            var at = items.Placing!.At;
            hand.Drag(items.FrameOn(false)!.TurnHandle()!.Value.At, at + (way.Normalized().Rotated(-MathF.PI / 2f) * 80f));
        });
        ctx.Check(MathF.Abs(Mathf.AngleDifference(items.Placing!.Turn, way.Angle())) < 0.02f, $"the turn handle follows the mouse ({items.Placing.Turn:0.00} of {way.Angle():0.00})");
        Step(ctx, hand, "a second move", () => hand.Drag(items.Placing!.At, (from + to) / 2f));

        var size = items.Placing.Size;
        var skins = new[] { -0.4f, 0.4f }.Select(t => (from + to) / 2f + (way.Normalized() * size.X * t)).Select(p => (hand.Hit(p)?.Target?.Skin, hand.At(p)?.Finished)).ToArray();
        ctx.Check(skins[0].Finished == (250, 10, 10) && skins[1].Finished == (10, 10, 250), $"red lies at its left end and blue at its right ({skins[0]}, {skins[1]})");
        ctx.Check(hand.Document.Items[0].Drawn.Select(d => d.Skin).Distinct().Count() > 1, $"on more than one texture ({string.Join(", ", hand.Document.Items[0].Drawn.Select(d => $"{d.Skin}/{d.Surface}"))})");

        // While the mouse holds it, the skins show without it. Escape puts it back.
        string look = Look(hand);
        hand.Press(items.Placing.At);
        hand.Move(items.Placing.At + new Vector2(30f, 0f));
        bool hidden = hand.At((from + to) / 2f + (way.Normalized() * size.X * 0.4f))?.Finished != (10, 10, 250);
        hand.Flat.Key(Key.Escape);
        hand.Release(items.Placing!.At);
        ctx.Check(hidden && Look(hand) == look && items.Picked != null && hand.Flat.Editor.Dialog == null, $"Escape puts a dragged item back");

        // From another side the frame follows the item, and the projection stays.
        hand.Send(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Middle, Position = Middle, Relative = new Vector2(40f, 10f) });
        hand.Step();
        ctx.Check(items.Placing.View != hand.View && items.FrameOn(false)?.Corners() != null, $"the frame shows from another side");
        Step(ctx, hand, "a move from another side", () =>
        {
            var at = items.FrameOn(false)!.Show(new[] { items.Placing!.At })![0];
            hand.Drag(at, at + new Vector2(8f, 5f));
        });

        Step(ctx, hand, "a strength", () =>
        {
            foreach (int strength in new[] { 80, 60, 50 })
            {
                hand.Bench.Pen.Strength = strength;
                hand.Flat.Editor.Step(0.1);
            }

            hand.Flat.Editor.Step(0.3);
        });
        hand.Press(new Vector2(5f, 5f));
        hand.Release(new Vector2(5f, 5f));
        ctx.Check(items.Picked == null, $"a press beside it lets it go");
    }

    private static void CheckMirrored(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var items = hand.Bench.ItemHand;
        Pick(hand, 0);
        var first = items.Placing!;

        // A flip can drop a copy from the plane's list that nothing is painted on any more, so the surfaces are held fixed.
        var on = hand.Document.Targets.ToArray();
        string look = Look(hand, on);
        foreach (var (name, button, sides) in new[] { ("horizontal", hand.Bench.Items.FlipAcross, new Vector2(-1f, 1f)), ("vertical", hand.Bench.Items.FlipDown, new Vector2(1f, -1f)) })
        {
            Step(ctx, hand, $"a {name} flip", () => Press(button));
            ctx.Check(items.Placing is { } flipped && flipped.Size == first.Size * sides && flipped.At == first.At, $"it turns over about its middle ({items.Placing!.Size})");
            Press(button);
            ctx.Check(Look(hand, on) == look && items.Placing == first, $"and a second one brings it back");
        }

        // From the corner across, over its left edge: one way alone, and with Shift in its own proportions.
        bool locked = false;
        var before = items.Locks;
        items.Locks = () => locked;
        var corners = items.FrameOn(false)!.Corners()!;
        var past = corners[3] + ((corners[3] - corners[2]) * 0.5f);
        hand.Press(corners[2]);
        hand.Move(past);
        var free = items.Placing!.Size;
        locked = true;
        hand.Step();
        var kept = items.Placing.Size;
        ctx.Check(free.X < 0f && free.Y > 0f && kept.X < 0f && Mathf.IsEqualApprox(MathF.Abs(kept.X / kept.Y), first.Size.X / first.Size.Y, 0.01f) && !Mathf.IsEqualApprox(kept.X, free.X, 1f),
            $"Shift keeps the proportions of a mirrored item while the mouse rests ({free}, then {kept})");
        locked = false;
        hand.Step();
        ctx.Check(items.Placing.Size == free, $"and lets them go again ({items.Placing.Size})");
        hand.Flat.Key(Key.Escape);
        hand.Release(past);
        ctx.Check(Look(hand, on) == look && items.Placing == first, $"Escape brings back the item as it was");
        var tool = hand.Bench.Tools.Tool;
        Step(ctx, hand, "a corner past the one beside it", () =>
        {
            hand.Press(corners[2]);
            hand.Move(past);
            hand.Flat.Key(Key.L, shift: true);
            hand.Flat.Key(Key.Kp7, shift: true);
            hand.Release(past);
            hand.Bench.Settle();
        });
        ctx.Check(items.Placing.Size.X < 0f && items.Placing.Size.Y > 0f && hand.Bench.Tools.Tool == tool, $"it stays mirrored, and no key took over meanwhile ({items.Placing.Size})");
        items.Locks = before;
        Step(ctx, hand, "a mirrored copy", () => Press(hand.Bench.Items.Copy));
        Pick(hand, 0);
        ctx.Check(items.Placing is { Size.X: < 0f }, $"which is mirrored too");
        Step(ctx, hand, "flattening it", () => Press(hand.Bench.Items.Flatten), seen: false);
    }

    private static void CheckText(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var bench = hand.Bench;
        bench.Pen.Strength = 100;
        hand.Ink(20, 230, 40, 12);
        Step(ctx, hand, "a text", () => Press(bench.Items.Text));
        Pick(hand, 0);
        var first = bench.ItemHand.Placing!;
        bench.Items.FocusText();
        foreach (char letter in "ÄB4")
        {
            hand.Flat.Key(letter == 'B' ? Key.B : Key.None, unicode: letter);
        }

        hand.Flat.Editor.Step(0.3);
        Step(ctx, hand, "another font", () =>
        {
            bench.Items.Face.Selected = 1;
            bench.Items.Face.EmitSignal(OptionButton.SignalName.ItemSelected, 1);
            hand.Flat.Editor.Step(0.3);
        });
        var typed = bench.ItemHand.Placing!;
        ctx.Check(typed is { Text: "ÄB4" } && typed.Font == PaintArt.Fonts[1] && bench.Tools.Tool is PaintBrushTool, $"typing changes the words, and the keys reach no tool ({typed.Text}, {typed.Font})");
        ctx.Check(Mathf.IsEqualApprox(typed.Size.Y, first.Size.Y) && typed.At == first.At, $"and the letters keep their height and place");
        hand.Step();
        ctx.Check(bench.Items.List.GetItemText(0) == "ÄB4", $"the list names it ({bench.Items.List.GetItemText(0)})");
        var inks = hand.Document.Items[^1].Drawn.SelectMany(d => d.Image.Rgba()!.Chunk(4)).Where(p => p[3] > 0).Select(p => (p[0], p[1], p[2])).Distinct().ToList();
        ctx.Check(inks.SequenceEqual(new[] { ((byte)20, (byte)230, (byte)40) }), $"in the picked colour ({string.Join(", ", inks.Take(4))})");
        foreach (string font in PaintArt.Fonts)
        {
            ctx.Check(PaintArt.Letters("Grüße", font) is { Height: > 50, Width: > 200 } letters && letters.Rgba()!.Where((_, i) => i % 4 == 3).Count(a => a == 255) > 500, $"{font} draws");
        }

        // Twice as wide and mirrored, which other words and another font keep.
        float Stretch() => bench.ItemHand.Placing is { Image: { } letters } text ? text.Size.X / text.Size.Y / ((float)letters.Width / letters.Height) : 0f;
        var ends = bench.ItemHand.FrameOn(false)!.Corners()!;
        Step(ctx, hand, "a stretched text", () => hand.Drag(ends[2], ends[3] + (ends[3] - ends[2])));
        float wide = Stretch(), high = bench.ItemHand.Placing!.Size.Y;
        foreach (var (words, font) in new[] { ("Grüße", 1), ("Grüße", 0), ("ÄB4", 1) })
        {
            bench.Items.Face.Selected = font;
            bench.Items.Words.Text = words;
            bench.Items.Words.EmitSignal(LineEdit.SignalName.TextChanged, words);
            hand.Flat.Editor.Step(0.3);
            bench.Settle();
            ctx.Check(wide is < -0.9f and > -1.1f && Mathf.IsEqualApprox(Stretch(), wide, 1e-3f) && Mathf.IsEqualApprox(bench.ItemHand.Placing.Size.Y, high),
                $"{words} in {PaintArt.Fonts[font]} keeps its stretch ({Stretch():0.000} of {wide:0.000}) and height");
        }

        hand.Flat.Key(Key.Enter);
        hand.Flat.Key(Key.Enter);
        ctx.Check(bench.ItemHand.Picked == null && hand.Flat.Editor.Dialog == null, $"Enter leaves the words and lets the item go");
    }

    // The text's texture picked at 8x: the skin doubles, its paint stays, and the text is drawn again on the finer grid.
    private static void CheckFiner(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var bench = hand.Bench;
        bench.Settle();
        if (hand.Document.Items.LastOrDefault(i => PaintPlacing.Read(i) is { Kind: PaintItemKind.Text }) is not { } text)
        {
            ctx.Check(false, $"a text to paint finer");
            return;
        }

        string skin = text.Drawn[0].Skin;
        int was = hand.Document.ScaleOf(skin), wide = hand.Document.Finished(new PaintTarget(skin)).Width;
        var piece = text.Drawn[0].Image;
        bench.Skins.Pick(skin);
        bench.Skins.Size.Selected = 3;
        bench.Skins.Size.EmitSignal(OptionButton.SignalName.ItemSelected, 3);
        bench.Settle();
        hand.Step();
        var now = hand.Document.Items.LastOrDefault(i => PaintPlacing.Read(i) is { Kind: PaintItemKind.Text })?.Drawn.FirstOrDefault(d => d.Skin == skin)?.Image;
        ctx.Check(hand.Document.ScaleOf(skin) == 8 && hand.Document.Finished(new PaintTarget(skin)).Width == wide * 8 / was, $"{skin} is painted at 8x ({hand.Document.ScaleOf(skin)}x, {hand.Document.Finished(new PaintTarget(skin)).Width} wide)");
        ctx.Check(now != null && Math.Abs(now.Width - (piece.Width * 8 / was)) < piece.Width * 8 / was / 10 && !now.Rgba()!.SequenceEqual(piece.Rescaled(was, 8).Rgba()!),
            $"and the text is drawn again at that size, not enlarged ({piece.Width} to {now?.Width} texels wide)");
    }

    private static void CheckList(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var bench = hand.Bench;
        var at = bench.ItemHand.Placing?.At ?? hand.Seam().To;
        hand.Ink(90, 90, 250, 6);
        hand.Flat.Key(Key.R);
        Step(ctx, hand, "a rectangle", () => hand.Drag(at - new Vector2(22f, 12f), at + new Vector2(22f, 12f)));
        hand.Flat.Key(Key.O);
        hand.Ink(250, 200, 10, 6);
        Step(ctx, hand, "an ellipse over it", () => hand.Drag(at - new Vector2(20f, 10f), at + new Vector2(20f, 10f)));
        ctx.Check(hand.At(at)?.Finished == (250, 200, 10), $"the newest item lies on top");

        Pick(hand, 0);
        ctx.Check(bench.Items.Up.Disabled && !bench.Items.Down.Disabled && bench.Tools.Tool != null, $"the topmost item goes down only");
        Step(ctx, hand, "a new order", () => Press(bench.Items.Down));
        ctx.Check(hand.At(at)?.Finished == (90, 90, 250), $"which brings the rectangle over the ellipse");
        Step(ctx, hand, "a copy", () => Press(bench.Items.Copy));
        Pick(hand, 1);
        ctx.Check(bench.ItemHand.Picked == hand.Document.Items[^2] && bench.ItemHand.Placing is { Kind: PaintItemKind.Ellipse }, $"which lies on its first in the list");
        Step(ctx, hand, "flattening the copy", () => Press(bench.Items.Flatten), seen: false);

        Pick(hand, 0);
        Step(ctx, hand, "Delete", () => hand.Flat.Key(Key.Delete));
        hand.Step();
        ctx.Check(bench.Items.List.ItemCount == hand.Document.Items.Count, $"the list has the {hand.Document.Items.Count} that are left");
    }

    private static void CheckKept(TestContext ctx, PaintPlaneSuites.PlaneHand hand, string root)
    {
        var editor = hand.Flat.Editor;
        var patterns = PatternLibrary.Load(RofFiles.For(ctx.DataRoot));
        string id = editor.Session!.Id;
        editor.Session.KeepCopy();
        var recovered = new PaintRecovery(Path.Combine(root, "recovery")).Load(id);
        ctx.Check(editor.Save(), $"the job is saved");
        var store = new PaintJobStore(PaintJobs.FolderIn(root));
        var saved = store.Load(id);
        string[] files = Directory.GetFiles(store.Folder, "job.json", SearchOption.AllDirectories);
        ctx.Check(files.Length == 1 && !File.ReadAllText(files[0]).Contains("secret", StringComparison.OrdinalIgnoreCase), $"the job does not name the picture's file");

        // Another machine's editor, without the font, and the job as a guest gets it.
        string other = File.ReadAllText(files[0]).Replace(PaintArt.Fonts[1], "No Such Font", StringComparison.Ordinal);
        File.WriteAllText(files[0], other);
        var elsewhere = store.Load(id);
        var flown = PaintJobFile.Flown(saved, Devastator);
        foreach (var (name, job) in new[] { ("the recovery copy", recovered), ("the saved job", saved), ("a machine without the font", elsewhere), ("the flown job", flown) })
        {
            var items = job.Planes[Devastator].Items;
            int same = hand.Document.Targets.Count(t => PaintJobSkins.Skin(job, Devastator, t.Skin, t.Surface, patterns.Skin) is not { } skin
                || skin.Width != hand.Document.Finished(t).Width || (skin.Shading.SequenceEqual(hand.Document.Finished(t).Shading)
                    && (!skin.HasOverlay || skin.Overlay!.SequenceEqual(hand.Document.Finished(t).Overlay!))));
            ctx.Check(items.Count == hand.Document.Items.Count && same == hand.Document.Targets.Count(), $"{name} has the {items.Count} items and the same skins ({same})");
            ctx.Check(items.All(i => PaintPlacing.Read(i) != null) == (job != flown), $"{name} {(job != flown ? "keeps them editable" : "holds no source and no words")}");
        }

        ctx.Check(saved.Planes[Devastator].Items.Select(i => PaintPlacing.Read(i)?.Size).SequenceEqual(hand.Document.Items.Select(i => PaintPlacing.Read(i)?.Size))
            && saved.Planes[Devastator].Items.Any(i => PaintPlacing.Read(i) is { Size.X: < 0f }), $"the mirrored text stays mirrored and stretched");
        ctx.Check(elsewhere.Planes[Devastator].Items.Select(PaintPlacing.Read).Any(i => i is { Text: "ÄB4", Font: "No Such Font", Image: not null }), $"the words come with their drawing");
    }

    private static void CheckRefused(TestContext ctx, PaintPlaneSuites.PlaneHand hand, string root, string good)
    {
        var bench = hand.Bench;
        var items = hand.Document.Items;
        byte[] whole = File.ReadAllBytes(good), huge = (byte[])whole.Clone(), cut = whole[..(whole.Length / 2)];
        (huge[16], huge[20]) = (0x40, 0x40);
        foreach (var (name, bytes) in new[] { ("noise", Enumerable.Range(0, 400).Select(i => (byte)(i * 37)).ToArray()), ("a cut file", cut), ("a huge size", huge), ("nothing", Array.Empty<byte>()) })
        {
            string file = Path.Combine(root, "bad.png");
            File.WriteAllBytes(file, bytes);
            bench.Messages.Clear();

            // The cut file passes every check of ours, and the engine's decoder prints an error for it.
            Engine.PrintErrorMessages = bytes != cut;
            bench.ItemHand.Import(file);
            Engine.PrintErrorMessages = true;
            ctx.Check(bench.Messages.Visible && hand.Document.Items == items, $"{name} is refused ({bench.Messages.Text})");
        }

        bench.ItemHand.Import(Path.Combine(root, "gone.png"));
        ctx.Check(bench.Messages.Visible && hand.Document.Items == items, $"and so is a file that is gone");

        bench.Clipboard = () => null;
        hand.Flat.Key(Key.V, ctrl: true);
        ctx.Check(hand.Document.Items == items, $"Ctrl+V does nothing without a picture");
        bench.Clipboard = () => Image.CreateFromData(64, 32, false, Image.Format.Rgba8, Halves(64, 32));
        Step(ctx, hand, "a pasted picture", () => hand.Flat.Key(Key.V, ctrl: true));
        Pick(hand, 0);
        Step(ctx, hand, "an image on a zone", () =>
        {
            bench.Items.AllParts.ButtonPressed = true;
            bench.Pen.Ink = PaintInk.Zone2;
            hand.Flat.Editor.Step(0.3);
        });
        var placing = bench.ItemHand.Placing!;
        var zones = Enumerable.Range(0, 400).Select(i => placing.Place(placing.Size * new Vector2((i % 20 / 20f) - 0.45f, (i / 20 / 20f) - 0.45f) * 0.9f)).Select(hand.At).OfType<PaintPick>().Select(p => p.Zones).ToList();
        ctx.Check(placing.Strength == 100 && zones.Count > 100 && zones.All(z => z == (0, 255, 0)), $"paints that zone with its alpha ({zones.Count} points, {string.Join(", ", zones.Distinct())})");
        hand.Flat.Key(Key.Delete);
    }

    private static void CheckLinked(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var bench = hand.Bench;
        while (hand.Document.Items.Count > 0)
        {
            Pick(hand, 0);
            hand.Flat.Key(Key.Delete);
        }

        (bench.Pen.Strength, bench.Pen.Filled) = (100, true);
        hand.Bench.Fit();
        hand.Step();
        var at = hand.Shared();
        hand.Ink(200, 20, 90, 12);
        hand.Flat.Key(Key.R);
        bench.Layers.Surface.Switch.ButtonPressed = false;
        hand.Drag(at - new Vector2(22f, 12f), at + new Vector2(22f, 12f));
        var others = hand.Others(at);
        ctx.Check(hand.On(at) && others.All(p => !hand.Shows(p, at)), $"an item lies on its surface alone");
        Step(ctx, hand, "Linked Places", () =>
        {
            bench.Layers.Surface.Switch.ButtonPressed = true;
            hand.Flat.Editor.Step(0.3);
        });
        ctx.Check(hand.On(at) && others.Count > 0 && others.All(p => hand.Shows(p, at)), $"which brings it to the {others.Count} places that share its texels");
        var item = hand.Document.Items[0];
        hand.Flat.Key(Key.Delete);
        bench.Layers.Surface.Switch.ButtonPressed = false;
        CheckCrowd(ctx, hand, item);
    }

    private static void CheckCrowd(TestContext ctx, PaintPlaneSuites.PlaneHand hand, PaintItem item)
    {
        hand.Document.Place(Enumerable.Range(0, PaintDocument.MostItems).Select(_ => item.With(item.Drawn)).ToArray());
        Pick(hand, 0);
        Press(hand.Bench.Items.Copy);
        hand.Bench.Settle();
        ctx.Check(hand.Document.Items.Count == PaintDocument.MostItems && hand.Bench.Messages.Text == Lines.Format("paint.items_full", PaintDocument.MostItems),
            $"one item past the limit is refused with the limit's own message ({hand.Bench.Messages.Text})");
        hand.Flat.Key(Key.Z, ctrl: true);
    }

    private static void CheckFlat(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var (flat, bench) = (hand.Flat, hand.Bench);
        bench.Layers.Texture.ButtonPressed = true;
        bench.Layers.Surface.Switch.ButtonPressed = true;
        hand.Step();
        hand.Ink(30, 40, 50, 8);
        flat.Key(Key.R);
        Step(ctx, hand, "a rectangle on the flat view", () => flat.Drag(new Vector2(100f, 80f), new Vector2(160f, 110f)));
        Pick(hand, 0);
        var item = bench.ItemHand.Placing!;
        ctx.Check(item.View == null && item.On == bench.Texture.Target && flat.At(130, 95).Finished == (30, 40, 50), $"it holds its place on {item.On.Skin}");
        Step(ctx, hand, "a move there", () => flat.Drag(new Vector2(130f, 95f), new Vector2(150f, 125f)));
        Step(ctx, hand, "a resize there", () => flat.Drag(new Vector2(180f, 140f), new Vector2(200f, 150f)));
        item = bench.ItemHand.Placing!;
        ctx.Check(item.Corners()[0].DistanceTo(new Vector2(120f, 110f)) < 0.1f && item.Corners()[2].DistanceTo(new Vector2(200f, 150f)) < 0.1f, $"it lies where the handles were put ({item.Corners()[0]} to {item.Corners()[2]})");
        flat.CheckShown(ctx, "after an item's moves");
        string look = Look(hand);
        hand.Flat.Key(Key.Enter);
        flat.Key(Key.B);
        Step(ctx, hand, "an image on the flat view", () => bench.ItemHand.Import(Path.Combine(ctx.ScratchDir, Suite, "holiday-in-secret.png")));
        ctx.Check(hand.Document.Items[^1] is var last && PaintPlacing.Read(last) is { View: null } && Look(hand) != look, $"goes to the view painted on last");
        Pick(hand, 0);
        var image = bench.ItemHand.Placing!;
        var ends = image.Corners();
        (int R, int G, int B) Left() => bench.ItemHand.Placing is { } now ? flat.At((int)(now.At.X - MathF.Abs(now.Size.X / 4f)), (int)now.At.Y).Finished : default;
        bool red = Left() == (250, 10, 10);
        bench.ItemHand.Locks = () => true;
        Step(ctx, hand, "a mirrored image there with Shift", () => flat.Drag(ends[2], ends[3] + ((ends[3] - ends[2]) * 0.5f)));
        bench.ItemHand.Locks = () => false;
        ctx.Check(red && Left() == (10, 10, 250) && bench.ItemHand.Placing is { Size: { X: < 0f, Y: > 0f } mirrored } && Mathf.IsEqualApprox(-mirrored.X / mirrored.Y, 2f, 0.01f), $"has its right half on the left ({Left()}, {bench.ItemHand.Placing!.Size})");

        // The fullest the left column gets: a picked line, and a picked text, over the texture list.
        hand.Flat.Key(Key.Enter);
        flat.Key(Key.L);
        flat.Drag(new Vector2(100f, 80f), new Vector2(160f, 110f));
        foreach (string full in new[] { "a line", "a text" })
        {
            hand.Step();
            foreach (var size in new[] { new Vector2(1024, 768), new Vector2(1280, 720) })
            {
                flat.Editor.Size = size;
                hand.Step();
                var needs = bench.GetParent().GetParent<Control>().GetCombinedMinimumSize();
                ctx.Check(needs.X <= size.X && needs.Y <= size.Y, $"the editor fits {size.X:0}x{size.Y:0} with {full} picked (needs {needs.X:0}x{needs.Y:0})");
            }

            Press(bench.Items.Text);
            bench.Settle();
        }
    }
}
