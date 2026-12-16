using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Mech3;
using CSVM.UI.Hangar;
using CSVM.UI.Paint;
using Godot;

namespace CSVM.Testing;

/// <summary>The paint editor's rivets, panel lines, wear and smoothing on the Devastator, driven by the mouse and the keys.</summary>
internal static class PaintDetailSuites
{
    private const string Devastator = "player_pfighter";
    private static readonly Key[] Keys = { Key.N, Key.J, Key.W, Key.S };

    [Suite("paint-detail",
        "the paint editor's rivets, panel lines, wear and smoothing, by input events from the Devastator's body to its wing: a "
        + "straight one waits for the release and Escape drops it, a row keeps its centimetres over the seam, and each stroke is one "
        + "undo step that comes back the same. They work from the top, inside a polygon, on linked places and on the flat view. A "
        + "save and an exported .BM hold them")]
    internal static void Detail(TestContext ctx) => PaintToolSuites.Open(ctx, "paint-detail", 4, flat =>
    {
        var hand = new PaintPlaneSuites.PlaneHand(flat);
        CheckStraight(ctx, hand);
        CheckRow(ctx, hand);
        CheckEach(ctx, hand, "turned");
        hand.Look(HangarPreviewSide.Top);
        CheckEach(ctx, hand, "from the top");
        CheckOutline(ctx, hand);
        CheckLinked(ctx, hand);
        CheckFlat(ctx, hand);
        CheckKept(ctx, hand);
    }, flat: false);

    private static void CheckStraight(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var (from, to) = hand.Seam();
        var pen = hand.Bench.Pen;
        hand.Flat.Key(Key.J);
        hand.Flat.Key(Key.Bracketright);
        ctx.Check(pen is { Straight: true, Width: 3 }, $"a panel line starts straight, and ] makes it wider ({pen.Width} cm)");
        hand.Flat.Key(Key.Bracketleft);
        hand.Press(from);
        hand.Move(to);
        hand.Step();
        ctx.Check(Painted(hand).Count == 0, $"it paints nothing before the release");
        hand.Flat.Key(Key.Escape);
        hand.Release(to);
        hand.Bench.Settle();
        ctx.Check(!hand.Document.CanUndo && hand.Flat.Editor.Dialog == null, $"Escape drops it and leaves the window open");
        hand.Click(to);
        ctx.Check(!hand.Document.CanUndo, $"a click draws no line");
        hand.Flat.Key(Key.N);
        hand.Click(to);
        ctx.Check(pen.Width == 3 && Painted(hand).Values.Sum() is > 4 and < 200, $"but sets one rivet of its own width ({Painted(hand).Values.Sum()} texels)");
        Undo(hand);
    }

    // The rivets' places come from the paint alone, for a way that goes over to another texture.
    private static void CheckRow(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var (from, to) = hand.Seam();
        hand.Flat.Key(Key.N);
        (hand.Bench.Pen.Width, hand.Bench.Pen.Spacing) = (6, 20);
        hand.Drag(from, to);

        // Where the mouse's way lies on a light head, by the metres gone.
        float gone = 0f;
        Vector3? last = null;
        var light = Texels(hand).Where(t => t.Put is { R: 255, A: > 150 }).Select(t => (t.Target, t.X, t.Y)).ToHashSet();
        var lit = new List<(float Gone, string Skin)>();
        for (int i = 0; i <= 4000; i++)
        {
            var hit = hand.Hit(from.Lerp(to, i / 4000f))!.Value;
            gone += last is { } before ? before.DistanceTo(hit.At) : 0f;
            last = hit.At;
            if (light.Contains((hit.Target!.Value, hit.X, hit.Y)))
            {
                lit.Add((gone, hit.Target.Value.Skin));
            }
        }

        var heads = new List<(float First, float Last, string Skin)>();
        foreach (var (at, skin) in lit)
        {
            if (heads.Count > 0 && at - heads[^1].Last < 0.08f)
            {
                heads[^1] = heads[^1] with { Last = at };
            }
            else
            {
                heads.Add((at, at, skin));
            }
        }

        var off = heads.Select(h => MathF.Abs(MathF.IEEERemainder((h.First + h.Last) / 2f, 0.2f))).ToList();
        ctx.Check(heads.Count == (int)(gone / 0.2f) + 1 && off.Max() < 0.03f && heads.Select(h => h.Skin).Distinct().Count() > 1,
            $"a row of rivets 20 cm apart holds over {string.Join(", ", heads.Select(h => h.Skin).Distinct())}: {heads.Count} on {gone:0.00} m, the worst {off.Max() * 100f:0.0} cm off");
        Undo(hand);
        (hand.Bench.Pen.Width, hand.Bench.Pen.Spacing) = (3, 10);
    }

    private static void CheckEach(TestContext ctx, PaintPlaneSuites.PlaneHand hand, string where)
    {
        var (from, to) = hand.Seam();
        hand.Ink(250, 0, 250, 12);
        foreach (var key in Keys)
        {
            string before = Hash(hand);
            hand.Flat.Key(key);
            hand.Drag(from, to);
            var put = Painted(hand);
            string once = Hash(hand);
            ctx.Check(put.Count > 1 && put.Keys.All(t => t.Surface != null) && hand.Document.ToPlane().Skins.Values.SelectMany(s => s.Surfaces.Values).All(l => l.Keys.SequenceEqual(new[] { PaintLayer.Shading })),
                $"{where}, {key} paints brightness on {put.Count} surfaces whatever ink is picked ({put.Values.Sum()} texels)");
            if (key == Key.S)
            {
                int values = Texels(hand).Select(t => t.Put with { A = 0 }).Distinct().Count();
                ctx.Check(values == 1, $"smoothing holds {values} value, and none of the texture's own");
            }

            hand.Flat.Key(Key.Z, ctrl: true);
            bool gone = Hash(hand) == before && !hand.Document.CanUndo;
            hand.Flat.Key(Key.Y, ctrl: true);
            bool back = Hash(hand) == once;
            Undo(hand);
            hand.Drag(from, to);
            ctx.Check(gone && back && Hash(hand) == once, $"{key} undoes in one step, comes back, and painted again is the same");
            Undo(hand);
        }
    }

    private static void CheckOutline(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var corners = PaintPolygonSuites.Corners(hand);
        Vector2 from = corners[0].Lerp(corners[3], 0.5f), to = corners[1].Lerp(corners[2], 0.5f), past = (to - from).Normalized() * 30f;
        PaintPolygonSuites.Outline(hand, corners);
        var inside = hand.Bench.Selection.Clip(hand.View)!.Cover(hand.Bench.Plane.Faces!, false);
        hand.Bench.Pen.Straight = false;
        foreach (var key in Keys)
        {
            hand.Flat.Key(key);
            hand.Drag(from - past, to + past);
            int put = 0, beyond = 0;
            foreach (var (target, x, y, _) in Texels(hand))
            {
                put++;
                beyond += inside.TryGetValue(target, out var mask) && mask.Area.Has(x, y) && mask.Row(x, y)[0] > 0 ? 0 : 1;
            }

            ctx.Check(put > 0 && beyond == 0, $"{key} stays inside the polygon ({put} texels, {beyond} outside)");
            Undo(hand);
        }

        hand.Bench.Pen.Straight = true;
        hand.Flat.Key(Key.Escape);
    }

    private static void CheckLinked(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var at = hand.Shared();
        var others = hand.Others(at);
        hand.Bench.Layers.Surface.Switch.ButtonPressed = true;
        foreach (var key in Keys)
        {
            hand.Flat.Key(key);
            hand.Drag(at - new Vector2(4f, 0f), at + new Vector2(4f, 0f));
            var put = Painted(hand);
            ctx.Check(put.Count > 0 && put.Keys.All(t => t.Surface == null) && others.Count > 0, $"linked, {key} paints what {others.Count + 1} places share ({put.Values.Sum()} texels)");
            Undo(hand);
        }

        hand.Bench.Layers.Surface.Switch.ButtonPressed = false;
    }

    private static void CheckFlat(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        var flat = hand.Flat;
        hand.Bench.Layers.Texture.ButtonPressed = true;
        hand.Step();
        var target = hand.Hit(hand.Seam().To)!.Value.Target!.Value;
        hand.Bench.Open(target);
        var face = hand.Bench.Plane.Faces!.Faces.Where(f => f.Own?.Target == target).MaxBy(f => System.Numerics.Vector3.Cross(f.AB, f.AC).Length())!;
        var (b, c) = (face.Ua + face.UAB, face.Ua + face.UAC);
        var middle = (face.Ua + b + c) / 3f;
        Vector2 Spot(System.Numerics.Vector2 corner)
        {
            var at = System.Numerics.Vector2.Lerp(middle, corner, 0.6f);
            return new Vector2(at.X - (MathF.Floor(middle.X / face.Own!.Width) * face.Own.Width), at.Y - (MathF.Floor(middle.Y / face.Own.Height) * face.Own.Height));
        }

        foreach (var key in Keys)
        {
            flat.Key(key);
            flat.Drag(Spot(b), Spot(c));
            var put = Painted(hand);
            ctx.Check(put.Count == 1 && put.ContainsKey(target), $"on the flat view {key} paints {target} alone ({string.Join(", ", put)})");
            flat.CheckShown(ctx, $"after {key}");
            Undo(hand);
        }

        hand.Bench.Layers.Texture.ButtonPressed = false;
        hand.Step();
    }

    private static void CheckKept(TestContext ctx, PaintPlaneSuites.PlaneHand hand)
    {
        // A pack holds what the surfaces share, so this is painted on linked places.
        var (from, to) = hand.Seam();
        hand.Bench.Layers.Surface.Switch.ButtonPressed = true;
        foreach (var key in Keys)
        {
            hand.Flat.Key(key);
            hand.Drag(from, to);
        }

        hand.Bench.Layers.Surface.Switch.ButtonPressed = false;
        var skins = Painted(hand).Keys.Select(t => t.Skin).ToList();
        ctx.Check(hand.Flat.Editor.Save(), $"the job is saved");
        var job = new PaintJobStore(PaintJobs.Current.Folder!).Load(hand.Flat.Editor.Session!.Id);
        ctx.Check(PaintJobFile.HashOf(job, Devastator) == Hash(hand), $"the file holds what the window does");

        // An export refuses a git working tree, which the run's scratch is in.
        string folder = Path.Combine(Path.GetTempPath(), $"csvm-paint-detail-{System.Environment.ProcessId}");
        Directory.CreateDirectory(folder);
        try
        {
            var library = PatternLibrary.Load(RofFiles.For(ctx.DataRoot));
            string made = PaintExport.Write(folder, job, PaintExportKind.Pack, new[] { new PaintExportPlane(Devastator, Devastator, skins) }, "FORTUNE", library.Skin);
            int same = skins.Count(s => File.ReadAllBytes(Path.Combine(made, "planes", Devastator, "paint", "FORTUNE", s + ".BM")).AsSpan()
                .SequenceEqual(hand.Document.Finished(new PaintTarget(s)).ToBytes()));
            ctx.Check(skins.Count > 1 && same == skins.Count, $"{same} of {skins.Count} exported .BM files are the window's textures byte for byte");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void Undo(PaintPlaneSuites.PlaneHand hand)
    {
        while (hand.Document.CanUndo)
        {
            hand.Flat.Key(Key.Z, ctrl: true);
        }
    }

    private static string Hash(PaintPlaneSuites.PlaneHand hand)
    {
        var open = hand.Flat.Editor.Session!.Job;
        var job = new PaintJob { Name = open.Name, Scale = open.Scale, Colors = open.Colors };
        job.Planes[Devastator] = hand.Document.ToPlane();
        return PaintJobFile.HashOf(job, Devastator);
    }

    // Every texel with a brightness of its own on the surface layers, and that brightness with its cover.
    private static List<(PaintTarget Target, int X, int Y, (byte R, byte G, byte B, byte A) Put)> Texels(PaintPlaneSuites.PlaneHand hand)
    {
        var found = new List<(PaintTarget Target, int X, int Y, (byte R, byte G, byte B, byte A) Put)>();
        foreach (var (name, skin) in hand.Document.ToPlane().Skins)
        {
            foreach (var (surface, layers) in skin.Surfaces.Select(s => ((string?)s.Key, s.Value)).Prepend((null, skin.Layers)))
            {
                if (!layers.TryGetValue(PaintLayer.Shading, out var image))
                {
                    continue;
                }

                var rgba = image.Rgba()!;
                for (int i = 0; i < rgba.Length; i += 4)
                {
                    if (rgba[i + 3] > 0)
                    {
                        found.Add((new PaintTarget(name, surface), image.X + (i / 4 % image.Width), image.Y + (i / 4 / image.Width), (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3])));
                    }
                }
            }
        }

        return found;
    }

    private static Dictionary<PaintTarget, int> Painted(PaintPlaneSuites.PlaneHand hand) => Texels(hand).GroupBy(t => t.Target).ToDictionary(g => g.Key, g => g.Count());
}
