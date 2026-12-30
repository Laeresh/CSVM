using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using Xunit;

namespace CSVM.Tests;

/// <summary>Layers edited in another paint program, over synthetic skins and scratch folders. The tests write the files as
/// such a program would. They look at the document, at what the job stores and at what is left on disk.</summary>
[Trait("Tier", "Quick")]
public class PaintOutsideTests
{
    private const string Plane = "player_test";
    private const int W = 160;
    private const int H = 96;
    private static readonly PaintTarget Wing = new("tst_wing");
    private static readonly PaintTarget Top = new("tst_wing", "left-wing-top");
    private static readonly PaintLayer[] Layers = { PaintLayer.Zones, PaintLayer.Paint, PaintLayer.Shading };

    private static readonly PaintBitmap Base = Detailed();

    private readonly string _root = TestData.TempDir();

    [Theory]
    [InlineData(PaintLayer.Zones)]
    [InlineData(PaintLayer.Paint)]
    [InlineData(PaintLayer.Shading)]
    public void ASaveShowsAsTheOtherProgramPaintedItAndIsOneStep(PaintLayer layer)
    {
        var (doc, copy) = Out(Wing);
        byte[] before = Layer(doc.Finished(Wing), layer), file = Held(copy, layer);
        var random = new Random(3);
        for (int i = 0; i < W * H; i++)
        {
            if (i % W is > 30 and < 90 && i / W is > 10 and < 70)
            {
                // Two amounts that fit beside each other, and any colour for the rest.
                int share = random.Next(256);
                (file[i * 4], file[(i * 4) + 1], file[(i * 4) + 2], file[(i * 4) + 3]) = layer == PaintLayer.Zones
                    ? ((byte)share, (byte)(255 - share), (byte)0, (byte)255)
                    : ((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), layer == PaintLayer.Paint ? (byte)random.Next(256) : (byte)255);
            }
        }

        Save(copy, layer, PngWriter.EncodeRgba(W, H, file));
        Assert.Equal(1, Take(doc, copy));
        Near(file, Layer(doc.Finished(Wing), layer), PaintCoat.Tolerance);
        Assert.Equal(0, Take(doc, copy));
        doc.Undo();
        Assert.False(doc.CanUndo);
        Assert.Equal(before, Layer(doc.Finished(Wing), layer));
        doc.Redo();

        // The finished skin is the one the game rebuilds from the saved job.
        Assert.Equal(Layer(doc.Finished(Wing), layer), Layer(PaintJobSkins.Skin(Saved(doc), Plane, Wing.Skin, null, Patterns)!, layer));
    }

    [Theory]
    [InlineData(0.15)]
    [InlineData(0.5)]
    [InlineData(0.8)]
    public void ASoftBrushOverTheWholeShadingBringsNoOriginalTexelIntoTheJob(double strength)
    {
        var (doc, copy) = Out(Wing);
        foreach (int ink in new[] { 0, 255 })
        {
            byte[] file = Held(copy, PaintLayer.Shading);
            for (int i = 0; i < file.Length; i++)
            {
                // Under half of the picture, so that a faint brush is no change of profile.
                if (i / 4 % W < 70 && i % 4 != 3)
                {
                    file[i] = (byte)Math.Round((file[i] * (1 - strength)) + (ink * strength));
                }
            }

            Save(copy, PaintLayer.Shading, PngWriter.EncodeRgba(W, H, file));
            Assert.Equal(1, Take(doc, copy));
            Near(file, Layer(doc.Finished(Wing), PaintLayer.Shading), 4);
            Assert.Null(ShippedPaintCheck.OriginalPicture(Saved(doc), new[] { "FORTUNE" }, Patterns));

            // Pure black or white at about the brush's strength is what the painter put down.
            byte[] stored = Saved(doc).Planes[Plane].Skins[Wing.Skin].Layers[PaintLayer.Shading].Rgba()!;
            if (ink == 0)
            {
                int pure = Enumerable.Range(0, stored.Length / 4).Count(i => stored[i * 4] < 40 && Math.Abs(stored[(i * 4) + 3] - (strength * 255)) < 12);
                Assert.True(pure > stored.Length / 4 * 0.9, $"{pure} of {stored.Length / 4}");
            }
        }
    }

    [Fact]
    public void AFlatToneOverTheShadingIsStoredAsThatToneWithoutTheDetailUnderIt()
    {
        var (doc, copy) = Out(Wing);
        byte[] file = Held(copy, PaintLayer.Shading);
        Box(file, 20, 20, 60, 40, 90, 90, 90, 255);
        Save(copy, PaintLayer.Shading, PngWriter.EncodeRgba(W, H, file));
        Take(doc, copy);
        var image = Saved(doc).Planes[Plane].Skins[Wing.Skin].Layers[PaintLayer.Shading];
        byte[] stored = image.Rgba()!;
        int whole = 0, inside = 0;
        for (int y = 24; y < 56; y++)
        {
            for (int x = 24; x < 76; x++)
            {
                int at = (((y - image.Y) * image.Width) + x - image.X) * 4;
                inside++;
                whole += stored.AsSpan(at, 4).SequenceEqual(new byte[] { 90, 90, 90, 255 }) ? 1 : 0;
            }
        }

        Assert.True(whole > inside * 0.95, $"{whole} of {inside}");
    }

    [Fact]
    public void PuttingTheOldTexelsBackLeavesNothingInTheJob()
    {
        var (doc, copy) = Out(Wing);
        foreach (var layer in Layers)
        {
            byte[] was = Held(copy, layer), file = (byte[])was.Clone();
            Box(file, 10, 10, 50, 50, 255, 0, 0, 255);
            Save(copy, layer, PngWriter.EncodeRgba(W, H, file));
            Take(doc, copy);
            Assert.NotEmpty(Saved(doc).Planes[Plane].Skins[Wing.Skin].Layers);
            Save(copy, layer, PngWriter.EncodeRgba(W, H, was));
            Assert.Equal(1, Take(doc, copy));
            Assert.Empty(Saved(doc).Planes[Plane].Skins[Wing.Skin].Layers);
        }
    }

    [Fact]
    public void ColoursThatHoldMoreThanOneAmountOfPaintShareIt()
    {
        var (doc, copy) = Out(Wing);
        byte[] file = Held(copy, PaintLayer.Zones);
        Box(file, 0, 0, 80, 96, 255, 255, 255, 255);
        Box(file, 80, 0, 80, 96, 250, 250, 0, 255);
        Save(copy, PaintLayer.Zones, PngWriter.EncodeRgba(W, H, file));
        Take(doc, copy);
        var bm = doc.Finished(Wing);
        for (int i = 0; i < W * H; i++)
        {
            Assert.InRange(bm.Slot1[i] + bm.Slot2[i] + bm.Slot3[i], 252, 257);
        }

        Assert.InRange(doc.Pick(Wing, 120, 40)!.Value.Zones.Third, 0, 2);
        byte[] stored = Saved(doc).Planes[Plane].Skins[Wing.Skin].Layers[PaintLayer.Zones].Rgba()!;
        Assert.All(Enumerable.Range(0, stored.Length / 4), i => Assert.InRange(stored[i * 4] + stored[(i * 4) + 1] + stored[(i * 4) + 2], 0, 258));
    }

    [Fact]
    public void AProgramThatDropsTheColourUnderTransparentTexelsOrMovesEachALittleChangesNothing()
    {
        var (doc, copy) = Out(Wing);
        byte[] paint = Held(copy, PaintLayer.Paint);
        Assert.Contains(Enumerable.Range(0, W * H), i => paint[(i * 4) + 3] == 0);
        for (int i = 0; i < W * H; i++)
        {
            if (paint[(i * 4) + 3] == 0)
            {
                paint.AsSpan(i * 4, 3).Fill(200);
            }
        }

        Save(copy, PaintLayer.Paint, PngWriter.EncodeRgba(W, H, paint));
        var random = new Random(8);
        foreach (var layer in new[] { PaintLayer.Zones, PaintLayer.Shading })
        {
            byte[] file = Held(copy, layer);
            for (int i = 0; i < file.Length; i++)
            {
                file[i] = i % 4 == 3 ? (byte)255 : (byte)Math.Clamp(file[i] + random.Next(-4, 5), 0, 255);
            }

            Save(copy, layer, PngWriter.EncodeRgba(W, H, file));
        }

        Assert.Equal(0, Take(doc, copy));
        Assert.False(doc.CanUndo);
        Assert.Null(copy.Left);
    }

    [Fact]
    public void AColourProfileOverTheWholePictureIsRefusedAndTheLayerStays()
    {
        var (doc, copy) = Out(Wing);
        byte[] was = Held(copy, PaintLayer.Shading), file = (byte[])was.Clone();
        for (int i = 0; i < file.Length; i++)
        {
            file[i] = i % 4 == 3 ? (byte)255 : (byte)Math.Round(Math.Pow(file[i] / 255.0, 1.15) * 255);
        }

        Save(copy, PaintLayer.Shading, PngWriter.EncodeRgba(W, H, file));
        Refused(copy, PaintOutsideFault.Shifted);
        Assert.Equal(0, Take(doc, copy));
        Assert.Contains("(surface)", copy.Left);
        copy.Forget();
        Assert.Null(copy.Left);

        // A stroke that is as faint, but on a part of the picture, is paint.
        file = (byte[])was.Clone();
        for (int i = 0; i < 40 * W * 4; i++)
        {
            file[i] = i % 4 == 3 ? (byte)255 : (byte)(file[i] * 0.9);
        }

        Save(copy, PaintLayer.Shading, PngWriter.EncodeRgba(W, H, file));
        Assert.Equal(1, Take(doc, copy));
    }

    [Fact]
    public void WhatIsRubbedOutOfZonesOrShadingShowsTheOriginalAgain()
    {
        var (doc, copy) = Out(Wing, d => Stroke(d, new PaintBrush(PaintLayer.Shading, 250, 10, 10)));
        byte[] file = Held(copy, PaintLayer.Shading);
        Box(file, 0, 0, W, H, 0, 0, 0, 0);
        Save(copy, PaintLayer.Shading, PngWriter.EncodeRgba(W, H, file));
        Take(doc, copy);
        Near(Layer(PaintJobSkins.Scaled(Base, 4, 4), PaintLayer.Shading), Layer(doc.Finished(Wing), PaintLayer.Shading), 0);
    }

    [Fact]
    public void PaintOfBothSidesStaysAndTheLastSaveWinsWhereTheyMeet()
    {
        var (doc, copy) = Out(Wing);
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 10, 200, 30), 40, 40);
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 10, 200, 30), 100, 40);
        byte[] file = Held(copy, PaintLayer.Paint);
        Box(file, 90, 30, 20, 20, 200, 10, 10, 255);
        Save(copy, PaintLayer.Paint, PngWriter.EncodeRgba(W, H, file));
        Assert.Equal(1, Take(doc, copy));
        Assert.Equal((10, 200, 30, 255), doc.Pick(Wing, 40, 40)!.Value.Paint);
        Assert.Equal((200, 10, 10, 255), doc.Pick(Wing, 100, 40)!.Value.Paint);
        doc.Undo();
        Assert.Equal((10, 200, 30, 255), doc.Pick(Wing, 100, 40)!.Value.Paint);

        // What was taken back does not return with the next save of the same file.
        Box(file, 120, 60, 10, 10, 1, 2, 250, 255);
        Save(copy, PaintLayer.Paint, PngWriter.EncodeRgba(W, H, file));
        Assert.Equal(1, Take(doc, copy));
        Assert.Equal((10, 200, 30, 255), doc.Pick(Wing, 100, 40)!.Value.Paint);
        Assert.Equal((1, 2, 250, 255), doc.Pick(Wing, 125, 65)!.Value.Paint);
    }

    [Fact]
    public void ASecondCopyHoldsThePaintOfBothAndTheFirstGoesOnWorking()
    {
        var (doc, first) = Out(Wing);
        Stroke(doc, new PaintBrush(PaintLayer.Paint, 10, 200, 30), 40, 40);
        var second = PaintOutside.Write(_root, Plane, Wing, doc.Brushed(Wing));
        Assert.Equal("tst_wing-2", Path.GetFileName(second.Folder));
        Assert.Equal(10, Held(second, PaintLayer.Paint)[((40 * W) + 40) * 4]);
        foreach (var (copy, x) in new[] { (first, 100), (second, 130) })
        {
            byte[] file = Held(copy, PaintLayer.Paint);
            Box(file, x, 60, 10, 10, (byte)x, 0, 0, 255);
            Save(copy, PaintLayer.Paint, PngWriter.EncodeRgba(W, H, file));
            Assert.Equal(1, Take(doc, copy));
        }

        Assert.Equal((10, 100, 130), (doc.Pick(Wing, 40, 40)!.Value.Paint.R, doc.Pick(Wing, 105, 65)!.Value.Paint.R, doc.Pick(Wing, 135, 65)!.Value.Paint.R));
    }

    [Fact]
    public void SmallStepsAddUpOverSeveralSaves()
    {
        var (doc, copy) = Out(Wing);
        byte[] file = Held(copy, PaintLayer.Shading);
        int taken = 0;
        for (int round = 0; round < 3; round++)
        {
            for (int i = 0; i < 40 * W * 4; i++)
            {
                file[i] = i % 4 == 3 ? (byte)255 : (byte)Math.Min(255, file[i] + 3);
            }

            Save(copy, PaintLayer.Shading, PngWriter.EncodeRgba(W, H, file));
            taken += Take(doc, copy);
        }

        Assert.Equal(1, taken);
    }

    [Fact]
    public void AHalfWrittenFileWaitsAndCountsOnceItIsWhole()
    {
        var (doc, copy) = Out(Wing);
        byte[] file = Held(copy, PaintLayer.Paint);
        Box(file, 10, 10, 30, 30, 5, 6, 7, 255);
        byte[] png = PngWriter.EncodeRgba(W, H, file);
        foreach (int part in new[] { 0, 5, 40, png.Length / 2, png.Length - 12, png.Length - 1 })
        {
            File.WriteAllBytes(At(copy, PaintLayer.Paint), png[..part]);
            Assert.Empty(copy.Look());
            Assert.False(doc.CanUndo);
        }

        // A file written into the old one's place has its length at once, and the old end.
        byte[] mixed = (byte[])png.Clone();
        mixed.AsSpan(png.Length / 2, 200).Clear();
        File.WriteAllBytes(At(copy, PaintLayer.Paint), mixed);
        Assert.Empty(copy.Look());
        Refused(copy, PaintOutsideFault.Unreadable);

        File.WriteAllBytes(At(copy, PaintLayer.Paint), png);
        Assert.Equal(1, Take(doc, copy));
        Assert.Equal((5, 6, 7, 255), doc.Pick(Wing, 20, 20)!.Value.Paint);
    }

    [Fact]
    public void AnUnreadableFileThatStaysTheSameIsRefusedOncePatienceIsOver()
    {
        var (_, copy) = Out(Wing);
        copy.Patience = TimeSpan.Zero;
        File.WriteAllBytes(At(copy, PaintLayer.Paint), new byte[40]);
        Assert.Empty(copy.Look());
        Assert.Equal(PaintOutsideFault.Unreadable, Assert.Single(copy.Look()).Fault);
    }

    [Fact]
    public void AnUnreadableFileThatKeepsChangingKeepsWaiting()
    {
        var (_, copy) = Out(Wing);
        copy.Patience = TimeSpan.Zero;
        foreach (int length in new[] { 5, 40, 300, 2000 })
        {
            File.WriteAllBytes(At(copy, PaintLayer.Paint), new byte[length]);
            Assert.Empty(copy.Look());
        }
    }

    [Fact]
    public void AFileReplacedByRenameOrDeletedAndWrittenAgainCounts()
    {
        var (doc, copy) = Out(Wing);
        string at = At(copy, PaintLayer.Paint);
        byte[] file = Held(copy, PaintLayer.Paint);
        Box(file, 10, 10, 30, 30, 5, 6, 7, 255);
        File.WriteAllBytes(at + ".new", PngWriter.EncodeRgba(W, H, file));
        File.Move(at, at + "~");
        Assert.Equal(0, Take(doc, copy));
        File.Move(at + ".new", at);
        Assert.Equal(1, Take(doc, copy));

        File.Delete(at);
        Assert.Equal(0, Take(doc, copy));
        Assert.Null(copy.Left);
        Assert.Equal((5, 6, 7, 255), doc.Pick(Wing, 20, 20)!.Value.Paint);
        Box(file, 60, 10, 30, 30, 50, 60, 70, 255);
        File.WriteAllBytes(at, PngWriter.EncodeRgba(W, H, file));
        Assert.Equal(1, Take(doc, copy));

        copy.Delete();
        Assert.False(Directory.Exists(copy.Folder));
    }

    [Fact]
    public void AnotherSizeAndAForeignFileAreRefusedAndAGoodSaveEndsThat()
    {
        var (doc, copy) = Out(Wing);
        byte[] file = Held(copy, PaintLayer.Paint);
        Save(copy, PaintLayer.Paint, PngWriter.EncodeRgba(W / 2, H, new byte[W * H * 2]));
        var save = Assert.Single(copy.Look());
        Assert.Equal((PaintOutsideFault.Size, (W / 2, H)), (save.Fault, save.Size));
        copy.Answer(save, taken: false);
        Assert.Empty(copy.Look());
        Assert.Contains("(free paint)", copy.Left);

        // A header that promises 8 GB is refused by its 33 bytes.
        byte[] bomb = PngWriter.EncodeRgba(1, 1, new byte[4]);
        BinaryPrimitives.WriteInt32BigEndian(bomb.AsSpan(16), 46000);
        BinaryPrimitives.WriteInt32BigEndian(bomb.AsSpan(20), 46000);
        Save(copy, PaintLayer.Paint, bomb);
        Refused(copy, PaintOutsideFault.Size);
        foreach (string foreign in new[] { "not a picture at all", "ÿØÿà a photo", string.Empty })
        {
            Save(copy, PaintLayer.Paint, Encoding.Latin1.GetBytes(foreign.PadRight(foreign.Length == 0 ? 0 : 80)));
            Refused(copy, PaintOutsideFault.Unreadable);
        }

        Assert.Equal(0, Take(doc, copy));
        Box(file, 10, 10, 30, 30, 5, 6, 7, 255);
        Save(copy, PaintLayer.Paint, PngWriter.EncodeRgba(W, H, file));
        Assert.Equal(1, Take(doc, copy));
        Assert.Null(copy.Left);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 4)]
    [InlineData(0, 8)]
    [InlineData(0, 16)]
    [InlineData(2, 16)]
    [InlineData(3, 2)]
    [InlineData(3, 8)]
    [InlineData(4, 8)]
    [InlineData(4, 16)]
    [InlineData(6, 16)]
    public void EveryKindOfPngReadsAsItsNumbers(int type, int depth)
    {
        const int w = 13, h = 5;
        int channels = type switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 }, most = (1 << depth) - 1;
        var random = new Random(type + depth);
        int[] samples = Enumerable.Range(0, w * h * channels).Select(_ => random.Next(Math.Min(most, 199) + 1) * (most > 255 ? 257 : 1)).ToArray();
        byte[] palette = Enumerable.Range(0, 600).Select(i => (byte)(i * 7)).ToArray(), clear = { 0, 90 };
        byte[] png = Encoded(w, h, depth, type, samples, type == 3 ? palette : null, type == 3 ? clear : null, gamma: 100000);
        Assert.Equal((w, h), PngImage.ReadSize(png, any: true));
        Assert.Null(PngImage.ReadSize(png));
        byte[] read = PngImage.DecodeAny(png)!.Rgba;
        for (int i = 0; i < w * h; i++)
        {
            byte Level(int c) => (byte)Math.Round(samples[(i * channels) + c] * 255.0 / most);
            byte[] want = type switch
            {
                3 => new[] { palette[samples[i] * 3], palette[(samples[i] * 3) + 1], palette[(samples[i] * 3) + 2], samples[i] < 2 ? clear[samples[i]] : (byte)255 },
                2 => new byte[] { Level(0), Level(1), Level(2), 255 },
                6 => new[] { Level(0), Level(1), Level(2), Level(3) },
                4 => new[] { Level(0), Level(0), Level(0), Level(1) },
                _ => new byte[] { Level(0), Level(0), Level(0), 255 },
            };
            Assert.Equal(want, read[(i * 4)..((i * 4) + 4)]);
        }

        if (type == 3)
        {
            Assert.Null(PngImage.DecodeAny(Encoded(w, h, depth, type, samples, palette[..3], null)));
        }
    }

    [Fact]
    public void AGreyOrA16BitShadingIsTakenAsItsTones()
    {
        var (doc, copy) = Out(Wing);
        byte[] grey = Held(copy, PaintLayer.Shading);
        Box(grey, 30, 30, 40, 40, 200, 200, 200, 255);
        int[] samples = Enumerable.Range(0, W * H).Select(i => grey[i * 4] * 257).ToArray();
        Save(copy, PaintLayer.Shading, Encoded(W, H, 16, 0, samples, null, null));
        Assert.Equal(1, Take(doc, copy));
        Assert.Equal((200, 200, 200), doc.Pick(Wing, 50, 50)!.Value.Shading);
        byte[] now = Layer(doc.Finished(Wing), PaintLayer.Shading), was = Layer(Base4(), PaintLayer.Shading);
        Assert.InRange(Enumerable.Range(0, W * H).Count(i => now[i * 4] == 200 && was[i * 4] != 200), 1400, 1600);
    }

    [Fact]
    public void ASurfaceGetsItsOwnCopyWithTheFirstSaveAndUndoTakesItAway()
    {
        var (doc, copy) = Out(Top);
        Assert.Equal("tst_wing left-wing-top", Path.GetFileName(copy.Folder));
        Assert.DoesNotContain(Top, doc.Targets);
        byte[] file = Held(copy, PaintLayer.Paint);
        Box(file, 10, 10, 30, 30, 5, 6, 7, 255);
        Save(copy, PaintLayer.Paint, PngWriter.EncodeRgba(W, H, file));
        Take(doc, copy);
        Assert.Contains(Top, doc.Targets);
        Assert.Equal((5, 6, 7, 255), doc.Pick(Top, 20, 20)!.Value.Paint);
        Assert.NotEqual((5, 6, 7, 255), doc.Pick(Wing, 20, 20)!.Value.Paint);
        doc.Undo();
        Assert.DoesNotContain(Top, doc.Targets);
    }

    [Fact]
    public void PaintOnTheSharedSkinShowsOnASurfaceWithPaintOfItsOwn()
    {
        var (doc, copy) = Out(Wing, d => Stroke(d, new PaintBrush(PaintLayer.Paint, 10, 200, 30), 40, 40, Top));
        byte[] file = Held(copy, PaintLayer.Paint);
        Assert.Equal(0, file[(((40 * W) + 40) * 4) + 1] == 200 ? 1 : 0);
        Box(file, 30, 30, 20, 20, 200, 10, 10, 255);
        Save(copy, PaintLayer.Paint, PngWriter.EncodeRgba(W, H, file));
        Take(doc, copy);
        Assert.Equal((200, 10, 10, 255), doc.Pick(Top, 40, 40)!.Value.Paint);
        Box(file, 30, 30, 20, 20, 0, 0, 0, 0);
        Save(copy, PaintLayer.Paint, PngWriter.EncodeRgba(W, H, file));
        Take(doc, copy);
        Assert.Equal((0, 0), (doc.Pick(Top, 40, 40)!.Value.Paint.A, doc.Pick(Wing, 40, 40)!.Value.Paint.A));
    }

    [Fact]
    public void PlacedItemsStayOutOfTheFilesAndAboveWhatComesBack()
    {
        var doc = Open();
        var square = new PaintPlacing(PaintItemKind.Rectangle) { Layer = PaintLayer.Paint, Ink = (1, 250, 1), Strength = 100, On = Wing };
        doc.Place(new[] { doc.Made(square, new Dictionary<PaintTarget, PaintMask> { [Wing] = new(new PaintArea(30, 30, 20, 20), Enumerable.Repeat((byte)255, 400).ToArray()) }) });
        var copy = PaintOutside.Write(_root, Plane, Wing, doc.Brushed(Wing));
        byte[] file = Held(copy, PaintLayer.Paint);
        Assert.NotEqual(250, file[(((40 * W) + 40) * 4) + 1]);
        Box(file, 20, 20, 40, 40, 200, 10, 10, 255);
        Save(copy, PaintLayer.Paint, PngWriter.EncodeRgba(W, H, file));
        Take(doc, copy);
        Assert.Equal((1, 250, 1, 255), doc.Pick(Wing, 40, 40)!.Value.Paint);
        Assert.Equal((200, 10, 10, 255), doc.Pick(Wing, 25, 25)!.Value.Paint);
        Assert.Single(doc.Items);
    }

    [Fact]
    public void DeletingTakesTheLayersAndTheirBackupsAndLeavesThePlayersOwnFiles()
    {
        var (_, copy) = Out(Wing);
        File.Copy(At(copy, PaintLayer.Paint), At(copy, PaintLayer.Paint) + "~");
        string own = Path.Combine(copy.Folder, "my wing.kra");
        File.WriteAllText(own, "mine");
        copy.Delete();
        Assert.Equal(new[] { own }, Directory.GetFileSystemEntries(copy.Folder));
    }

    [Fact]
    public void LeftoversGoOnceNobodyHasSavedThereForADay()
    {
        var (_, copy) = Out(Wing);
        PaintOutside.Sweep(_root, DateTime.UtcNow);
        PaintOutside.Sweep(_root, DateTime.UtcNow.AddHours(20));
        Assert.Equal(3, Directory.GetFiles(copy.Folder).Length);
        PaintOutside.Sweep(_root, DateTime.UtcNow.AddHours(25));
        Assert.Empty(Directory.GetFileSystemEntries(_root));
        PaintOutside.Sweep(Path.Combine(_root, "none"), DateTime.UtcNow);
    }

    [Fact]
    public void NothingGoesIntoAGitWorkingTree()
    {
        Directory.CreateDirectory(Path.Combine(_root, ".git"));
        Assert.Throws<InvalidDataException>(() => PaintOutside.Write(Path.Combine(_root, "userdata", "PaintOutside"), Plane, Wing, Open().Brushed(Wing)));
        Assert.Single(Directory.GetFileSystemEntries(_root));
    }

    private static PaintDocument Open()
    {
        var job = new PaintJob { Name = "Test", Scale = 4 };
        job.Planes[Plane] = new PaintJobPlane();
        var doc = new PaintDocument(job, Plane, Patterns);
        doc.AddSkin(Wing.Skin, W / 4, H / 4);
        return doc;
    }

    private static PaintJob Saved(PaintDocument doc)
    {
        var job = new PaintJob { Name = "Test", Scale = 4 };
        job.Planes[Plane] = doc.ToPlane();
        return job;
    }

    private static void Stroke(PaintDocument doc, PaintBrush brush, int x = 50, int y = 50, PaintTarget? on = null)
    {
        doc.Begin(brush);
        doc.Dab(on ?? Wing, x, y);
        doc.End();
    }

    // Takes all there is, as the editor does, and answers how many undo steps that made.
    private static int Take(PaintDocument doc, PaintOutside copy)
    {
        int steps = 0;
        foreach (var save in copy.Look())
        {
            Assert.Equal(PaintOutsideFault.None, save.Fault);
            steps += doc.Bring(copy.Target, save.Layer, save.Rgba!, save.Touched!)!.Count > 0 ? 1 : 0;
            copy.Answer(save, taken: true);
        }

        return steps;
    }

    private static void Refused(PaintOutside copy, PaintOutsideFault fault)
    {
        var save = Assert.Single(copy.Look(last: true));
        Assert.Equal(fault, save.Fault);
        copy.Answer(save, taken: false);
    }

    private static string At(PaintOutside copy, PaintLayer layer) => Directory.GetFiles(copy.Folder, "*" + PaintExport.EndingOf(layer)).Single();

    private static byte[] Held(PaintOutside copy, PaintLayer layer) => PngImage.DecodeAny(File.ReadAllBytes(At(copy, layer)))!.Rgba;

    // Two saves within one tick of the disk's clock, which no painter manages, would count as one.
    private static void Save(PaintOutside copy, PaintLayer layer, byte[] png)
    {
        string at = At(copy, layer);
        var was = File.GetLastWriteTimeUtc(at);
        File.WriteAllBytes(at, png);
        if (File.GetLastWriteTimeUtc(at) <= was)
        {
            File.SetLastWriteTimeUtc(at, was.AddMilliseconds(20));
        }
    }

    private static void Box(byte[] rgba, int x, int y, int w, int h, byte r, byte g, byte b, byte a)
    {
        for (int i = 0; i < w * h; i++)
        {
            int at = (((y + (i / w)) * W) + x + (i % w)) * 4;
            (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (r, g, b, a);
        }
    }

    private static byte[] Layer(PaintBitmap bm, PaintLayer layer) => PngImage.Decode(PaintExport.LayerPng(bm, layer))!.Rgba;

    private static PaintBitmap Base4() => PaintJobSkins.Scaled(Base, 4, 4);

    private static void Near(byte[] want, byte[] got, int within)
    {
        for (int i = 0; i < want.Length; i += 4)
        {
            Assert.True(PaintCoat.Apart(want.AsSpan(i, 4), got.AsSpan(i, 4)) <= Math.Max(within, 0),
                $"texel {i / 4}: wanted {string.Join(",", want[i..(i + 4)])}, got {string.Join(",", got[i..(i + 4)])}");
        }
    }

    // A PNG as another program may write one, its rows filtered by the one above.
    private static byte[] Encoded(int width, int height, int depth, int type, int[] samples, byte[]? palette, byte[]? clear, uint gamma = 0)
    {
        int across = samples.Length / height, stride = ((across * depth) + 7) / 8;
        var raw = new MemoryStream();
        var above = new byte[stride];
        for (int y = 0; y < height; y++)
        {
            var row = new byte[stride];
            for (int x = 0; x < across; x++)
            {
                int value = samples[(y * across) + x];
                if (depth == 16)
                {
                    BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(x * 2), (ushort)value);
                }
                else
                {
                    row[x * depth / 8] |= (byte)(value << (8 - depth - (x * depth % 8)));
                }
            }

            raw.WriteByte(2);
            raw.Write(row.Zip(above, (a, b) => (byte)(a - b)).ToArray());
            above = row;
        }

        var packed = new MemoryStream();
        using (var zip = new ZLibStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            zip.Write(raw.ToArray());
        }

        var file = new MemoryStream();
        file.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        byte[] header = new byte[13], word = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = ((byte)depth, (byte)type);
        Chunk("IHDR", header);
        if (gamma != 0)
        {
            BinaryPrimitives.WriteUInt32BigEndian(word, gamma);
            Chunk("gAMA", word);
        }

        if (palette != null)
        {
            Chunk("PLTE", palette);
        }

        if (clear != null)
        {
            Chunk("tRNS", clear);
        }

        Chunk("IDAT", packed.ToArray());
        Chunk("IEND", Array.Empty<byte>());
        return file.ToArray();

        void Chunk(string name, byte[] data)
        {
            byte[] size = new byte[4], crc = new byte[4], body = Encoding.ASCII.GetBytes(name).Concat(data).ToArray();
            BinaryPrimitives.WriteInt32BigEndian(size, data.Length);
            BinaryPrimitives.WriteUInt32BigEndian(crc, PngWriter.Crc32(body));
            file.Write(size);
            file.Write(body);
            file.Write(crc);
        }
    }

    private static PaintBitmap? Patterns(string pattern, string skin) => pattern == "FORTUNE" && skin == Wing.Skin ? Base : null;

    // Rivets and lines on a slope, two zones with a third between them, and artwork of which some is clear with a colour.
    private static PaintBitmap Detailed()
    {
        const int w = W / 4, h = H / 4, n = w * h;
        var bm = new PaintBitmap { Width = w, Height = h, Shading = new byte[n * 3], Slot1 = new byte[n], Slot2 = new byte[n], Slot3 = new byte[n], Overlay = new byte[n * 4], HasOverlay = true };
        var random = new Random(11);
        for (int i = 0; i < n; i++)
        {
            int x = i % w, y = i / w, tone = 110 + (x * 2) + (x % 5 == 0 ? -60 : 0) + (y % 6 == 0 ? 50 : 0) + random.Next(-12, 13);
            bm.Shading.AsSpan(i * 3, 3).Fill((byte)Math.Clamp(tone, 20, 235));
            (bm.Slot1[i], bm.Slot2[i], bm.Slot3[i]) = (x + y) % 9 < 4 ? ((byte)255, (byte)0, (byte)0) : x % 7 == 0 ? ((byte)60, (byte)95, (byte)100) : ((byte)0, (byte)255, (byte)0);
            (bm.Overlay[i * 4], bm.Overlay[(i * 4) + 1], bm.Overlay[(i * 4) + 2], bm.Overlay[(i * 4) + 3]) = ((byte)random.Next(256), (byte)random.Next(256), 77, x > 20 ? (byte)random.Next(60, 256) : (byte)0);
        }

        return bm;
    }

    private (PaintDocument Doc, PaintOutside Copy) Out(PaintTarget target, Action<PaintDocument>? first = null)
    {
        var doc = Open();
        first?.Invoke(doc);

        // Only the steps that a save makes are counted.
        var plain = first == null ? doc : new PaintDocument(Saved(doc), Plane, Patterns);
        return (plain, PaintOutside.Write(_root, Plane, target, plain.Brushed(target)));
    }
}
