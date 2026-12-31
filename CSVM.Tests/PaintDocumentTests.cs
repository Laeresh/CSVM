using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Paint;
using Xunit;

namespace CSVM.Tests;

/// <summary>The paint document over synthetic skins: what a stroke, an eraser, a fill and an undo leave in the
/// layers. Above all, the finished skin it keeps up to date equals the one the game rebuilds.</summary>
[Trait("Tier", "Quick")]
public class PaintDocumentTests
{
    private const string Plane = "player_test";
    private static readonly PaintTarget Wing = new("tst_wing");
    private static readonly PaintTarget Top = new("tst_wing", "wing-l_top");
    private static readonly PaintTarget Under = new("tst_wing", "wing-l_under");
    private static readonly PaintTarget Fin = new("tst_fin");

    // 40x24 in the game, so 160x96 at 4x: more than one tile each way, and none of them whole.
    private static readonly Dictionary<string, PaintBitmap> Bases = new()
    {
        ["tst_wing"] = Synthetic(20, 24, 3, artwork: true),
        ["tst_fin"] = Synthetic(40, 24, 4, artwork: false),
    };

    /// <summary>A preview that copies only the reported areas has to end with the very bytes of a full rebuild.</summary>
    [Theory]
    [InlineData(1, 4, false)]
    [InlineData(2, 4, true)]
    [InlineData(3, 2, false)]
    [InlineData(4, 1, false)]
    [InlineData(5, 2, true)]
    [InlineData(6, 1, false)]
    public void TheFinishedSkinEqualsTheRebuiltOneAfterAnyOperations(int seed, int scale, bool blank)
    {
        var random = new Random(seed);
        var doc = Open(WithItems(scale, blank));
        var targets = new[] { Wing, Top, Under, Fin };
        var shown = targets.ToDictionary(t => t, t => Copied(doc.Finished(t)));
        int w = 40 * scale, h = 24 * scale;
        for (int round = 0; round < 40; round++)
        {
            var changes = new List<PaintChange>();
            switch (random.Next(9))
            {
                case 6:
                    var cover = targets.Where(_ => random.Next(2) == 0).ToDictionary(t => t, _ => Noise(random, w, h));
                    changes.AddRange(doc.Place(doc.Items.Append(doc.Made(RandomItem(random), cover)).ToArray())!);
                    break;
                case 7 when doc.Items.Count > 0:
                    changes.AddRange(doc.Hide(doc.Items[random.Next(doc.Items.Count)]));
                    changes.AddRange(doc.Place(doc.Items.OrderBy(_ => random.Next()).Skip(random.Next(2)).ToArray())!);
                    break;
                case 8 when doc.Items.Count > 0:
                    var before = targets.Select(t => Copied(doc.Finished(t))).ToArray();
                    int count = doc.Items.Count;
                    changes.AddRange(doc.Flatten(doc.Items[random.Next(count)]));
                    Assert.InRange(doc.Items.Count, 0, count - 1);
                    foreach (var (want, target) in before.Zip(targets))
                    {
                        Same(want, doc.Finished(target));
                    }

                    break;
                case 2:
                    changes.AddRange(doc.Reset(targets[random.Next(targets.Length)]));
                    break;
                case 0:
                    changes.AddRange(doc.Undo());
                    break;
                case 1:
                    changes.AddRange(doc.Redo());
                    break;
                default:
                    doc.Begin(RandomBrush(random));
                    for (int i = random.Next(1, 5); i > 0; i--)
                    {
                        var target = targets[random.Next(targets.Length)];
                        var selection = random.Next(3) == 0 ? Noise(random, w, h) : null;
                        changes.AddRange(random.Next(4) switch
                        {
                            0 => doc.Cover(target, Noise(random, w, h), selection),
                            1 => doc.Fill(target, random.Next(w), random.Next(h), random.Next(80), null, selection),
                            _ => doc.Line(target, random.Next(-9, w + 9), random.Next(-9, h + 9), random.Next(-9, w + 9), random.Next(-9, h + 9), selection),
                        });
                    }

                    doc.End();
                    break;
            }

            foreach (var change in changes)
            {
                Upload(doc.Finished(change.Target), shown[change.Target], change.Area);
            }

            // Packing the pictures is what takes the time, so most rounds only compare the areas.
            var job = round % 8 == 7 ? Saved(doc, scale) : null;
            foreach (var target in targets)
            {
                var rebuilt = job == null ? null : PaintJobSkins.Skin(job, Plane, target.Skin, target.Surface, Patterns);
                var finished = doc.Finished(target);
                if (rebuilt is { } game && game.Width == w && game.Height == h)
                {
                    Same(game, finished);
                }

                if (target.Surface == null || doc.Targets.Contains(target))
                {
                    Same(finished, shown[target]);
                }
                else
                {
                    // A surface without a copy shows the skin itself, so its own picture is of no use any more.
                    Assert.Same(doc.Finished(Wing), finished);
                    shown[target] = Copied(finished);
                }
            }
        }
    }

    [Fact]
    public void AFullUndoGivesTheSavedPlaneBackAndRedoTheEditedOne()
    {
        var job = WithItems(4, false);
        var doc = Open(job);
        string before = PaintJobFile.HashOf(Saved(doc, 4), Plane);
        Assert.Equal(PaintJobFile.HashOf(job, Plane), before);

        var random = new Random(9);
        for (int i = 0; i < 12; i++)
        {
            Stroke(doc, RandomBrush(random), d => d.Line(i % 2 == 0 ? Top : Fin, random.Next(160), random.Next(96), random.Next(160), random.Next(96)));
        }

        var edited = Saved(doc, 4);
        string after = PaintJobFile.HashOf(edited, Plane);
        Assert.NotEqual(before, after);
        Assert.Same(job.Planes[Plane].Items[0], edited.Planes[Plane].Items[0]);

        string zip = Path.Combine(TestData.TempDir(), "job.zip");
        PaintJobFile.Save(edited, zip);
        Assert.Equal(after, PaintJobFile.HashOf(Saved(Open(PaintJobFile.Load(zip)), 4), Plane));

        while (doc.CanUndo)
        {
            doc.Undo();
        }

        Assert.Equal(before, PaintJobFile.HashOf(Saved(doc, 4), Plane));
        while (doc.CanRedo)
        {
            doc.Redo();
        }

        Assert.Equal(after, PaintJobFile.HashOf(Saved(doc, 4), Plane));
    }

    [Fact]
    public void OneStrokeNeverCoversMoreThanItsStrength_AndTheNextAddsToIt()
    {
        var doc = Open(Empty(4));
        var brush = new PaintBrush(PaintLayer.Paint, 10, 200, 30) { Size = 20, Strength = 0.5, Hardness = 0.5 };
        Stroke(doc, brush, d =>
        {
            d.Dab(Fin, 70, 50);
            d.Line(Fin, 60, 50, 90, 50);
            d.Line(Fin, 90, 50, 60, 50);
            return d.Cover(Fin, Full(255));
        });

        Assert.All(Layer(doc, Fin, PaintLayer.Paint).Chunk(4), t => Assert.Equal(new byte[] { 10, 200, 30, 128 }, t));

        Stroke(doc, brush, d => d.Cover(Fin, Full(255)));
        Assert.Equal(192, Layer(doc, Fin, PaintLayer.Paint)[3]);
    }

    [Fact]
    public void ADabIsRoundAndAsHardAsItSays()
    {
        var doc = Open(Empty(4));
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 1) { Size = 20, Hardness = 1 }, d => d.Dab(Fin, 64, 48));
        var hard = Layer(doc, Fin, PaintLayer.Paint);
        Assert.Equal(new byte[] { 255, 255, 0 }, new[] { Amount(hard, 64, 48), Amount(hard, 73, 48), Amount(hard, 74, 48) });
        Assert.Equal(0, Amount(hard, 72, 56));

        doc.Undo();
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 1) { Size = 20, Hardness = 0 }, d => d.Dab(Fin, 64, 48));
        var soft = Layer(doc, Fin, PaintLayer.Paint);
        Assert.InRange(Amount(soft, 68, 48), 120, 200);
        Assert.True(Amount(soft, 64, 48) > Amount(soft, 68, 48) && Amount(soft, 68, 48) > Amount(soft, 72, 48));
    }

    [Fact]
    public void AZoneTakesTheOthersPlaceInProportion()
    {
        var doc = Open(Empty(1));
        Stroke(doc, PaintBrush.Zone(1), d => d.Cover(Fin, Full(255, 1)));
        Stroke(doc, PaintBrush.Zone(0) with { Strength = 0.25 }, d => d.Cover(Fin, Full(255, 1)));

        var pick = doc.Pick(Fin, 5, 5)!.Value;
        Assert.Equal((64, 191, 0), pick.Zones);
        Assert.Equal(1, pick.Zone);

        Stroke(doc, PaintBrush.Zone(0), d => d.Cover(Fin, Full(255, 1)));
        Assert.Equal((255, 0, 0), doc.Pick(Fin, 5, 5)!.Value.Zones);
    }

    [Theory]
    [InlineData(PaintLayer.Zones)]
    [InlineData(PaintLayer.Shading)]
    public void TheEraserBringsTheOriginalBack(PaintLayer layer)
    {
        var doc = Open(Empty(4));
        var untouched = Copied(doc.Finished(Wing));
        Stroke(doc, new PaintBrush(layer, 200, 20, 30) { Strength = 0.7 }, d => d.Cover(Wing, Full(255)));
        Assert.NotEqual(untouched.Shading.Concat(untouched.Slot1), doc.Finished(Wing).Shading.Concat(doc.Finished(Wing).Slot1));

        Stroke(doc, new PaintBrush(layer) { Erases = true }, d => d.Cover(Wing, Full(255)));

        Same(untouched, doc.Finished(Wing));
        Assert.Empty(Saved(doc, 4).Planes[Plane].Skins[Wing.Skin].Layers);
    }

    [Fact]
    public void TheEraserThinsFreePaintAndTheArtworkUnderItAlike()
    {
        // One texel with half-covering artwork, then half-covering paint over it.
        var source = Synthetic(1, 1, 0, artwork: true);
        new byte[] { 200, 100, 0, 128 }.CopyTo(source.Overlay!, 0);
        var job = Empty(1);
        job.Planes[Plane].Skins["one"] = new PaintJobSkin(1, 1);
        var doc = new PaintDocument(job, Plane, (_, skin) => skin == "one" ? source : Patterns("FORTUNE", skin));
        var one = new PaintTarget("one");
        var all = new PaintMask(new PaintArea(0, 0, 1, 1), new byte[] { 255 });
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 0, 100, 200) { Strength = 0.5 }, d => d.Cover(one, all));
        var before = doc.Pick(one, 0, 0)!.Value.Paint;

        Stroke(doc, new PaintBrush(PaintLayer.Paint) { Erases = true, Strength = 0.5 }, d => d.Cover(one, all));

        var after = doc.Pick(one, 0, 0)!.Value.Paint;
        Assert.InRange(after.A, (before.A / 2) - 2, (before.A / 2) + 2);
        Assert.InRange(after.R, before.R - 3, before.R + 3);
        Assert.InRange(after.B, before.B - 3, before.B + 3);

        Stroke(doc, new PaintBrush(PaintLayer.Paint) { Erases = true }, d => d.Cover(one, all));
        Assert.Equal(0, doc.Pick(one, 0, 0)!.Value.Paint.A);
        Assert.Equal(new[] { PaintLayer.Erase }, Saved(doc, 1).Planes[Plane].Skins["one"].Layers.Keys);
    }

    [Fact]
    public void AStrokeOverTwoSkinsIsOneStepAndReportsEachArea()
    {
        var doc = Open(Empty(4));
        doc.Begin(new PaintBrush(PaintLayer.Paint, 9) { Size = 4 });
        Assert.Equal(new PaintArea(0, 0, 160, 96), doc.Dab(Top, 15, 10).Single().Area);
        var changes = doc.Line(Top, 10, 10, 20, 10).Concat(doc.Dab(Fin, 100, 80)).ToList();
        doc.End();

        Assert.Equal(new[] { Top, Fin }, changes.Select(c => c.Target));
        Assert.Equal(new PaintArea(7, 7, 16, 6), changes[0].Area);
        Assert.Contains(Top, doc.Targets);

        Assert.Equal(new[] { Top, Fin }.ToHashSet(), doc.Undo().Select(c => c.Target).ToHashSet());
        Assert.False(doc.CanUndo);
        Assert.DoesNotContain(Top, doc.Targets);
        Assert.Empty(Saved(doc, 4).Planes[Plane].Skins);
    }

    [Fact]
    public void ACopyFollowsTheSkinAndOneNobodyPaintedCostsNothing()
    {
        var doc = Open(Empty(4));
        Assert.Same(doc.Finished(Wing), doc.Finished(Top));

        Stroke(doc, new PaintBrush(PaintLayer.Paint, 9), d => d.Dab(Top, 20, 20));
        Assert.NotSame(doc.Finished(Wing), doc.Finished(Top));
        Assert.Same(doc.Finished(Wing), doc.Finished(Under));

        doc.Begin(new PaintBrush(PaintLayer.Paint, 70));
        Assert.Equal(new[] { Wing, Top }, doc.Dab(Wing, 100, 50).Select(c => c.Target));
        doc.End();
        Assert.Equal(70, doc.Pick(Top, 100, 50)!.Value.Paint.R);

        // An eraser over a surface nobody painted takes the skin's paint off there, and only there.
        Stroke(doc, new PaintBrush(PaintLayer.Paint) { Erases = true }, d => d.Dab(Under, 100, 50));
        Assert.Equal((0, 70), (doc.Pick(Under, 100, 50)!.Value.Paint.A, doc.Pick(Wing, 100, 50)!.Value.Paint.R));

        // On the zones it has nothing to take away there, so there is no copy and no step.
        var fin = new PaintTarget(Fin.Skin, "fin-l");
        doc.Begin(new PaintBrush(PaintLayer.Zones) { Erases = true });
        Assert.Empty(doc.Dab(fin, 20, 20));
        doc.End();
        Assert.DoesNotContain(fin, doc.Targets);
    }

    /// <summary>Where the linked places share paint, none of them may hide a stroke.</summary>
    [Fact]
    public void PaintOnTheSharedSkinShowsOnASurfaceWithItsOwnPaint()
    {
        var doc = Open(Empty(4));
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 9, 9, 9) { Strength = 0.5 }, d => d.Dab(Top, 100, 50));
        Stroke(doc, new PaintBrush(PaintLayer.Paint) { Erases = true }, d => d.Dab(Under, 100, 50));
        var before = (doc.Pick(Top, 100, 50), doc.Pick(Under, 100, 50));

        Stroke(doc, new PaintBrush(PaintLayer.Paint, 200, 100, 50), d => d.Dab(Wing, 100, 50));
        Assert.All(new[] { Wing, Top, Under }, t => Assert.Equal((200, 100, 50, 255), doc.Pick(t, 100, 50)!.Value.Paint));

        // Twice the same colour changes nothing on the skin, and a copy under it still has to take it.
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 1, 1, 1), d => d.Dab(Top, 100, 50));
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 200, 100, 50), d => d.Dab(Wing, 100, 50));
        Assert.Equal((200, 100, 50, 255), doc.Pick(Top, 100, 50)!.Value.Paint);

        // The eraser goes through too.
        Stroke(doc, new PaintBrush(PaintLayer.Paint) { Erases = true }, d => d.Dab(Wing, 100, 50));
        Assert.All(new[] { Wing, Top, Under }, t => Assert.Equal(0, doc.Pick(t, 100, 50)!.Value.Paint.A));

        for (int i = 0; i < 4; i++)
        {
            doc.Undo();
        }

        Assert.Equal(before, (doc.Pick(Top, 100, 50), doc.Pick(Under, 100, 50)));
    }

    [Fact]
    public void ResetDropsASurfacesCopyAsOneStep()
    {
        var doc = Open(Empty(4));
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 9), d => d.Dab(Top, 20, 20));
        Stroke(doc, new PaintBrush(PaintLayer.Zones, 255), d => d.Dab(Top, 100, 50));
        var painted = Copied(doc.Finished(Top));

        Assert.Equal(new PaintChange(Top, new PaintArea(0, 0, 160, 96)), Assert.Single(doc.Reset(Top)));
        Assert.DoesNotContain(Top, doc.Targets);
        Assert.Same(doc.Finished(Wing), doc.Finished(Top));
        Assert.Empty(doc.Reset(Top));
        Assert.Empty(doc.Reset(Wing));
        Assert.Empty(Saved(doc, 4).Planes[Plane].Skins);

        doc.Undo();
        Same(painted, doc.Finished(Top));
        Assert.Contains(Top, doc.Targets);
        doc.Redo();
        Assert.DoesNotContain(Top, doc.Targets);
        doc.Undo();
        doc.Undo();
        Assert.Equal((9, 0, 0, 255), doc.Pick(Top, 20, 20)!.Value.Paint);
        Assert.Equal(doc.Pick(Wing, 100, 50), doc.Pick(Top, 100, 50));
    }

    [Fact]
    public void AFillStaysInTheColourTheIslandAndTheSelection()
    {
        var doc = Open(Empty(1));
        doc.Colors = new[] { new byte[] { 255, 0, 0 }, new byte[] { 0, 0, 255 }, new byte[3] };

        // Even grey with a bar of other colour from top to bottom, and a step of 3 within it.
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 100, 100, 100), d => d.Cover(Fin, Full(255, 1)));
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 103, 100, 100), d => d.Cover(Fin, Box(0, 10, 20, 4)));
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 0, 100, 100), d => d.Cover(Fin, Box(20, 0, 2, 24)));

        var brush = new PaintBrush(PaintLayer.Paint, 1, 2, 3);
        int Filled(Func<PaintDocument, IReadOnlyList<PaintChange>> fill)
        {
            Stroke(doc, brush, fill);
            int count = Enumerable.Range(0, 40 * 24).Count(i => doc.Pick(Fin, i % 40, i / 40)!.Value.Finished == (1, 2, 3));
            doc.Undo();
            return count;
        }

        Assert.Equal(20 * 10, Filled(d => d.Fill(Fin, 5, 5, 0)));
        Assert.Equal(20 * 24, Filled(d => d.Fill(Fin, 5, 5, 3)));
        Assert.Equal(4 * 12, Filled(d => d.Fill(Fin, 5, 5, 3, within: Box(4, 0, 4, 12))));
        Assert.Equal(4 * 6, Filled(d => d.Fill(Fin, 5, 5, 3, Box(4, 0, 4, 12), Box(0, 0, 40, 6))));
        Assert.Equal(0, Filled(d => d.Fill(Fin, 30, 5, 3, within: Box(4, 0, 4, 12))));
        Assert.Equal(40 * 24, Filled(d => d.Fill(Fin, 5, 5, 255)));
    }

    [Fact]
    public void ThePickerReadsWhatThePainterWouldDraw()
    {
        var doc = Open(Empty(1));
        doc.Colors = new[] { new byte[] { 250, 10, 40 }, new byte[] { 0, 130, 255 }, new byte[] { 77, 88, 99 } };
        var doubled = doc.Finished(Wing);
        for (int i = 0; i < 40 * 24; i++)
        {
            int x = i % 40, y = i / 40, at = ((23 - y) * 40) + x, r = doubled.Shading[at * 3];
            r = PlanePainter.Tint(PlanePainter.Tint(PlanePainter.Tint(r, doubled.Slot1[at], 250), doubled.Slot2[at], 0), doubled.Slot3[at], 77);
            Assert.Equal(PlanePainter.Over(r, doubled.Overlay![at * 4], doubled.Overlay[(at * 4) + 3]), doc.Pick(Wing, x, y)!.Value.Finished.R);
        }

        Assert.Equal((40, 24), (doubled.Width, doubled.Height));
        Assert.Null(doc.Pick(Wing, 40, 0));
    }

    [Fact]
    public void UndoIsBoundByMemoryAndKeepsTheLastStep()
    {
        // Each step over a painted skin holds its six tiles of 16 KiB.
        var doc = Open(Empty(4), 250 * 1024);
        for (byte i = 1; i < 9; i++)
        {
            Stroke(doc, new PaintBrush(PaintLayer.Paint, i), d => d.Cover(Fin, Full(255)));
            Assert.InRange(doc.HeldBytes, 0, 250 * 1024);
        }

        int steps = 0;
        for (; doc.CanUndo; steps++)
        {
            doc.Undo();
        }

        Assert.Equal(2, steps);
        Assert.Equal(6, doc.Pick(Fin, 0, 0)!.Value.Paint.R);

        var tight = Open(Empty(4), 1);
        Stroke(tight, new PaintBrush(PaintLayer.Paint, 1), d => d.Cover(Fin, Full(255)));
        Stroke(tight, new PaintBrush(PaintLayer.Paint, 2), d => d.Cover(Fin, Full(255)));
        Assert.NotEmpty(tight.Undo());
        Assert.False(tight.CanUndo);
    }

    [Fact]
    public void APictureThatDoesNotReadAndABaseThatDoesNotFitAreRefused()
    {
        string folder = Path.Combine(TestData.TempDir(), "job");
        PaintJobFile.Save(WithItems(1, false), folder);
        var job = PaintJobFile.Load(folder);
        File.Delete(Directory.GetFiles(Path.Combine(folder, "images"))[0]);

        Assert.Throws<InvalidDataException>(() => Open(job));
        Assert.Throws<InvalidDataException>(() => Open(Empty(1)).AddSkin("tst_odd", 30, 24));
        Assert.Throws<ArgumentException>(() => Open(Empty(1)).AddSkin(Wing.Skin, 80, 24));
    }

    [Fact]
    public void ACopyThePlaneHasNoRoomForTakesNoPaint()
    {
        // 4096x4096 a sheet, so the plane holds the skin and three copies.
        var big = new PaintJobSkin(1024, 1024);
        foreach (string surface in new[] { "a", "b", "c" })
        {
            big.Surfaces[surface] = new SortedDictionary<PaintLayer, PaintImage>();
        }

        var job = Empty(4);
        job.Planes[Plane].Skins["big"] = big;
        var doc = new PaintDocument(job, Plane, (_, _) => Synthetic(1, 1, 1, artwork: false));

        Assert.True(doc.CanPaint(new PaintTarget("big", "c")));
        Assert.False(doc.CanPaint(new PaintTarget("big", "d")));
        doc.Begin(new PaintBrush(PaintLayer.Paint, 9));
        Assert.Empty(doc.Dab(new PaintTarget("big", "d"), 10, 10));
    }

    private static PaintDocument Open(PaintJob job, long undoBytes = long.MaxValue)
    {
        var doc = new PaintDocument(job, Plane, Patterns, undoBytes);
        doc.AddSkin(Wing.Skin, 40, 24);
        doc.AddSkin(Fin.Skin, 40, 24);
        return doc;
    }

    private static void Stroke(PaintDocument doc, PaintBrush brush, Func<PaintDocument, IReadOnlyList<PaintChange>> paint)
    {
        doc.Begin(brush);
        paint(doc);
        doc.End();
    }

    private static PaintJob Saved(PaintDocument doc, int scale)
    {
        var job = new PaintJob { Name = "Test", Scale = scale };
        job.Planes[Plane] = doc.ToPlane();
        return job;
    }

    private static PaintJob Empty(int scale)
    {
        var job = new PaintJob { Name = "Test", Scale = scale };
        job.Planes[Plane] = new PaintJobPlane();
        return job;
    }

    // A job with layers on the skin and a copy, and items in two layers on both.
    private static PaintJob WithItems(int scale, bool blank)
    {
        var job = new PaintJob { Name = "Test", Scale = scale };
        var plane = job.Planes[Plane] = new PaintJobPlane { Blank = blank };
        var skin = plane.Skins[Wing.Skin] = new PaintJobSkin(40, 24);
        var random = new Random(5);
        PaintImage Picture()
        {
            int x = random.Next(30 * scale), y = random.Next(20 * scale), w = 40 * scale, h = 24 * scale;
            var rgba = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                if (i % w >= x && i / w >= y)
                {
                    random.NextBytes(rgba.AsSpan(i * 4, 4));
                }
            }

            return PaintImage.Edited(w, h, rgba)!;
        }

        skin.Layers[PaintLayer.Zones] = Picture();
        skin.Layers[PaintLayer.Paint] = Picture();
        skin.Surfaces[Top.Surface!] = new SortedDictionary<PaintLayer, PaintImage> { [PaintLayer.Shading] = Picture(), [PaintLayer.Erase] = Picture() };
        foreach (var layer in new[] { PaintLayer.Paint, PaintLayer.Zones })
        {
            var item = new PaintItem { Kind = "hologram", Layer = layer };
            item.Drawn.Add(new PaintPiece(Wing.Skin, null, Picture()));
            item.Drawn.Add(new PaintPiece(Wing.Skin, Top.Surface, Picture()));
            plane.Items.Add(item);
        }

        return job;
    }

    private static PaintBitmap? Patterns(string pattern, string skin) => pattern == "FORTUNE" ? Bases.GetValueOrDefault(skin) : null;

    private static PaintBitmap Synthetic(int w, int h, int seed, bool artwork)
    {
        var random = new Random(seed);
        byte[] Fill(int count)
        {
            var data = new byte[count];
            random.NextBytes(data);
            return data;
        }

        return new PaintBitmap
        {
            Width = w,
            Height = h,
            Shading = Fill(w * h * 3),
            Slot1 = Fill(w * h),
            Slot2 = Fill(w * h),
            Slot3 = Fill(w * h),
            Overlay = artwork ? Fill(w * h * 4).Select((b, i) => i % 4 == 3 && b < 90 ? (byte)0 : b).ToArray() : null,
            HasOverlay = artwork,
        };
    }

    private static PaintBrush RandomBrush(Random random) =>
        new(new[] { PaintLayer.Zones, PaintLayer.Paint, PaintLayer.Shading }[random.Next(3)], (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256))
        {
            Erases = random.Next(3) == 0,
            Strength = random.Next(3) == 0 ? 1 : random.NextDouble(),
            Size = random.Next(1, 50),
            Hardness = random.NextDouble(),
        };

    private static PaintPlacing RandomItem(Random random) => new(PaintItemKind.Rectangle)
    {
        Layer = new[] { PaintLayer.Zones, PaintLayer.Paint, PaintLayer.Shading }[random.Next(3)],
        Ink = ((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)),
        Strength = random.Next(1, 101),
        On = Wing,
    };

    private static PaintMask Noise(Random random, int w, int h)
    {
        int x = random.Next(-5, w), y = random.Next(-5, h);
        var area = new PaintArea(x, y, random.Next(1, w), random.Next(1, h));
        var amounts = new byte[area.Width * area.Height];
        random.NextBytes(amounts);
        return new PaintMask(area, amounts);
    }

    private static PaintMask Full(byte amount, int scale = 4) => Box(0, 0, 40 * scale, 24 * scale, amount);

    private static PaintMask Box(int x, int y, int w, int h, byte amount = 255) =>
        new(new PaintArea(x, y, w, h), Enumerable.Repeat(amount, w * h).ToArray());

    // A whole layer as it is saved, at 4x.
    private static byte[] Layer(PaintDocument doc, PaintTarget target, PaintLayer layer)
    {
        var image = Saved(doc, 4).Planes[Plane].Skins[target.Skin].Layers[layer];
        var whole = new byte[160 * 96 * 4];
        byte[] rgba = image.Rgba()!;
        for (int y = 0; y < image.Height; y++)
        {
            rgba.AsSpan(y * image.Width * 4, image.Width * 4).CopyTo(whole.AsSpan((((image.Y + y) * 160) + image.X) * 4));
        }

        return whole;
    }

    private static byte Amount(byte[] layer, int x, int y) => layer[(((y * 160) + x) * 4) + 3];

    private static PaintBitmap Copied(PaintBitmap bm) => new()
    {
        Width = bm.Width,
        Height = bm.Height,
        Shading = (byte[])bm.Shading.Clone(),
        Slot1 = (byte[])bm.Slot1.Clone(),
        Slot2 = (byte[])bm.Slot2.Clone(),
        Slot3 = (byte[])bm.Slot3.Clone(),
        Overlay = (byte[]?)bm.Overlay?.Clone(),
        HasOverlay = bm.HasOverlay,
    };

    private static void Upload(PaintBitmap from, PaintBitmap into, PaintArea area)
    {
        into.HasOverlay = from.HasOverlay;
        into.Overlay ??= new byte[into.Width * into.Height * 4];
        for (int y = area.Y; y < area.Bottom; y++)
        {
            int at = from.At(area.X, y), w = area.Width;
            from.Shading.AsSpan(at * 3, w * 3).CopyTo(into.Shading.AsSpan(at * 3));
            from.Slot1.AsSpan(at, w).CopyTo(into.Slot1.AsSpan(at));
            from.Slot2.AsSpan(at, w).CopyTo(into.Slot2.AsSpan(at));
            from.Slot3.AsSpan(at, w).CopyTo(into.Slot3.AsSpan(at));
            if (from.Overlay == null)
            {
                into.Overlay.AsSpan(at * 4, w * 4).Clear();
            }
            else
            {
                from.Overlay.AsSpan(at * 4, w * 4).CopyTo(into.Overlay.AsSpan(at * 4));
            }
        }
    }

    // A bitmap without artwork may hold an empty overlay or none at all. Nothing reads it.
    private static void Same(PaintBitmap expected, PaintBitmap actual)
    {
        Assert.Equal((expected.Width, expected.Height, expected.HasOverlay), (actual.Width, actual.Height, actual.HasOverlay));
        Assert.True(expected.Shading.AsSpan().SequenceEqual(actual.Shading), "shading");
        Assert.True(expected.Slot1.AsSpan().SequenceEqual(actual.Slot1), "slot 1");
        Assert.True(expected.Slot2.AsSpan().SequenceEqual(actual.Slot2), "slot 2");
        Assert.True(expected.Slot3.AsSpan().SequenceEqual(actual.Slot3), "slot 3");
        Assert.True(!expected.HasOverlay || expected.Overlay.AsSpan().SequenceEqual(actual.Overlay), "artwork");
    }
}
