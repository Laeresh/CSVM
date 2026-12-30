using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using Xunit;

namespace CSVM.Tests;

/// <summary>A paint job's exported files over synthetic skins and scratch folders. The <c>.BM</c> is read back, and the pack
/// goes through the game's own pack lookup. The PNGs' names and texels are read, and an export refuses some places.</summary>
[Trait("Tier", "Quick")]
public class PaintExportTests
{
    private const string Plane = "player_test";
    private const string Wing = "tst_wing";
    private const string Fin = "tst_fin";
    private const string Top = "left-wing-top";
    private static readonly PaintExportPlane Whole = new(Plane, "Test Plane", new[] { Fin, Wing, "tst_glass" });

    private readonly string _root = TestData.TempDir();

    public static TheoryData<int, int> Sizes()
    {
        var sizes = new TheoryData<int, int>();
        foreach (int scale in new[] { 1, 2, 4 })
        {
            foreach (var (w, h) in new[] { (16, 16), (32, 64), (48, 32), (256, 64), (256, 128) })
            {
                sizes.Add(w * scale, h * scale);
            }
        }

        sizes.Add(4096, 1024);
        sizes.Add(1, 3);
        return sizes;
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void AWrittenBmReadsBackByteForByte(int width, int height)
    {
        var bm = Noise(width, height, 1);
        byte[] file = bm.ToBytes();
        Assert.Equal(4 + (width * height * 10), file.Length);
        Assert.Equal((height, width), (file[0] | (file[1] << 8), file[2] | (file[3] << 8)));
        Same(bm, PaintBitmap.Load(file)!);
        Assert.True(file.AsSpan().SequenceEqual(PaintBitmap.Load(file)!.ToBytes()));
    }

    [Fact]
    public void ABmWithoutArtworkIsWrittenWithAnEmptyOne()
    {
        var bm = Noise(8, 4, 1);
        (bm.Overlay, bm.HasOverlay) = (null, false);
        var read = PaintBitmap.Load(bm.ToBytes())!;
        Assert.False(read.HasOverlay);
        Assert.Equal(new byte[8 * 4 * 4], read.Overlay);
        Assert.Throws<InvalidDataException>(() => new PaintBitmap { Width = 65536, Height = 1 }.ToBytes());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void APackHoldsEverySkinAsTheJobPaintsIt(int scale)
    {
        var job = Job(scale);
        string made = PaintExport.Write(Folder("HDModels"), job, PaintExportKind.Pack, new[] { Whole }, "HUGHES", Patterns);

        Assert.Equal(new[] { $"planes/{Plane}/paint/HUGHES/{Fin}.BM", $"planes/{Plane}/paint/HUGHES/{Wing}.BM" }, Files(made));
        using var models = HdModels.Open(_root, "HDModels");
        var livery = AirframeLivery.FromPack(models, Plane)!;
        foreach (string skin in new[] { Wing, Fin })
        {
            Same(PaintJobSkins.Skin(job, Plane, skin, null, Patterns)!, livery.Mask("HUGHES", skin)!);
            Assert.Null(livery.Mask("FORTUNE", skin));
        }
    }

    [Fact]
    public void TheSurfacesAPackLeavesOutAreTheOnesWithPaintOfTheirOwn()
    {
        var job = Job(2);
        var surfaces = job.Planes[Plane].Skins[Wing].Surfaces;
        surfaces["plain"] = new SortedDictionary<PaintLayer, PaintImage>();
        surfaces["lettered"] = new SortedDictionary<PaintLayer, PaintImage>();
        var text = new PaintItem { Kind = "text" };
        text.Drawn.Add(new PaintPiece(Wing.ToUpperInvariant(), "lettered", Square(9)));
        job.Planes[Plane].Items.Add(text);
        Assert.Equal(new[] { new PaintTarget(Wing, Top), new PaintTarget(Wing, "lettered") }, PaintExport.LeftOut(job, Plane));
    }

    [Fact]
    public void FinishedSkinsAreOnePngEachWithTheSurfacesCopiesApart()
    {
        var job = Job(2);
        string made = PaintExport.Write(_root, job, PaintExportKind.Skins, new[] { Whole }, "FORTUNE", Patterns);
        Assert.Equal(new[] { $"Test Plane/{Fin}.png", $"Test Plane/{Wing} {Top}.png", $"Test Plane/{Wing}.png" }, Files(made));
        foreach (var (file, surface) in new[] { ($"{Wing}.png", null), ($"{Wing} {Top}.png", Top) })
        {
            var bm = PaintJobSkins.Skin(job, Plane, Wing, surface, Patterns)!;
            var png = PngImage.TryLoad(Path.Combine(made, "Test Plane", file))!;
            Assert.Equal((bm.Width, bm.Height), (png.Width, png.Height));
            Assert.Equal(PlanePainter.Tinted(bm, job.Colors), png.Rgba);
        }
    }

    [Fact]
    public void LayersAreThreePngsEachWithTheirRowsTopDown()
    {
        var job = Job(1);
        string made = PaintExport.Write(_root, job, PaintExportKind.Layers, new[] { Whole }, "FORTUNE", Patterns);
        Assert.Equal(9, Files(made).Length);
        var bm = PaintJobSkins.Skin(job, Plane, Wing, Top, Patterns)!;
        TgaImage Read(string layer) => PngImage.TryLoad(Path.Combine(made, "Test Plane", $"{Wing} {Top} ({layer}).png"))!;
        var (zones, paint, shading) = (Read("zones"), Read("free paint"), Read("surface"));
        for (int i = 0; i < bm.Width * bm.Height; i++)
        {
            int at = bm.At(i % bm.Width, i / bm.Width);
            Assert.Equal(new byte[] { bm.Slot1[at], bm.Slot2[at], bm.Slot3[at], 255 }, zones.Rgba[(i * 4)..((i * 4) + 4)]);
            Assert.Equal(bm.Overlay![(at * 4)..((at * 4) + 4)], paint.Rgba[(i * 4)..((i * 4) + 4)]);
            Assert.Equal(bm.Shading[(at * 3)..((at * 3) + 3)], shading.Rgba[(i * 4)..((i * 4) + 3)]);
        }
    }

    [Fact]
    public void ASecondExportLeavesTheFirstAsItIs()
    {
        var job = Job(1);
        string first = PaintExport.Write(_root, job, PaintExportKind.Pack, new[] { Whole }, "FORTUNE", Patterns);
        string mine = Path.Combine(first, "planes", Plane, "paint", "FORTUNE", Wing + ".BM");
        File.WriteAllText(mine, "mine");
        string second = PaintExport.Write(_root, job, PaintExportKind.Pack, new[] { Whole }, "FORTUNE", Patterns);
        Assert.Equal(("Shark", "Shark-2"), (Path.GetFileName(first), Path.GetFileName(second)));
        Assert.Equal("mine", File.ReadAllText(mine));
        Assert.Equal(Files(first), Files(second));
    }

    [Fact]
    public void AFailureLeavesNothingBehind()
    {
        // The first skin is written by the time the second fails.
        PaintBitmap? Failing(string pattern, string skin) => skin == Wing ? throw new IOException("the disk is full") : Patterns(pattern, skin);
        Assert.Throws<IOException>(() => PaintExport.Write(_root, Job(1), PaintExportKind.Pack, new[] { Whole }, "FORTUNE", Failing));
        Assert.Throws<InvalidDataException>(() => PaintExport.Write(_root, Job(1), PaintExportKind.Pack, new[] { Whole }, "FORTUNE", (_, _) => null));
        Assert.Throws<DirectoryNotFoundException>(() => PaintExport.Write(Path.Combine(_root, "gone"), Job(1), PaintExportKind.Pack, new[] { Whole }, "FORTUNE", Patterns));

        // Stopped while the second skin is made, with the first one written.
        using var stop = new System.Threading.CancellationTokenSource();
        PaintBitmap? Stopping(string pattern, string skin)
        {
            if (skin == Wing)
            {
                stop.Cancel();
            }

            return Patterns(pattern, skin);
        }

        Assert.Throws<OperationCanceledException>(() => PaintExport.Write(_root, Job(1), PaintExportKind.Pack, new[] { Whole }, "FORTUNE", Stopping, stop.Token));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public void NothingIsWrittenIntoAGitWorkingTree()
    {
        string clone = Folder("clone"), worktree = Folder("worktree"), link = Path.Combine(_root, "link");
        Directory.CreateDirectory(Path.Combine(clone, ".git"));
        File.WriteAllText(Path.Combine(worktree, ".git"), "gitdir: elsewhere");
        string inside = Folder(Path.Combine("clone", "a", "b"));
        PaintSessionTests.Link(link, Path.Combine(clone, "a"));
        try
        {
            foreach (string folder in new[] { clone, inside, worktree, link, Path.Combine(link, "b") })
            {
                Assert.Contains("git", Assert.Throws<InvalidDataException>(() => PaintExport.Write(folder, Job(1), PaintExportKind.Skins, new[] { Whole }, "FORTUNE", Patterns)).Message);
            }

            Assert.Empty(Directory.EnumerateFileSystemEntries(inside));
        }
        finally
        {
            // ⚠ Never recursive: this takes the link and leaves what it points at.
            Directory.Delete(link);
        }
    }

    [Fact]
    public void NamesFromAJobNeverLeaveTheFolder()
    {
        string folder = Folder("out");
        var job = Job(1);
        job.Name = "../../evil";
        job.Planes["../../up"] = job.Planes[Plane];
        string made = PaintExport.Write(folder, job, PaintExportKind.Skins, new[] { new PaintExportPlane("../../up", "..\\..\\C:up", new[] { Wing }) }, "FORTUNE", Patterns);
        Assert.Equal(Path.Combine(folder, "evil"), made);
        Assert.All(Files(made), f => Assert.DoesNotContain("..", f));
        Assert.Throws<InvalidDataException>(() => PaintExport.Write(folder, job, PaintExportKind.Pack, new[] { Whole with { Node = "../../up" } }, "FORTUNE", Patterns));
        Assert.Throws<InvalidDataException>(() => PaintExport.Write(folder, job, PaintExportKind.Pack, new[] { Whole }, "../FORTUNE", Patterns));
        Assert.Equal(new[] { "out" }, Directory.EnumerateFileSystemEntries(_root).Select(Path.GetFileName));
        Assert.Single(Directory.EnumerateFileSystemEntries(folder));
    }

    [Fact]
    public void ASnapshotHoldsTheUnsavedStrokeAndSavesNothing()
    {
        var store = new PaintJobStore(Folder("Paint"));
        string id = store.Add(Job(1));
        var session = new PaintSession(store, new PaintRecovery(Folder("recovery")), id, store.Load(id), Patterns, _ => new[] { new PaintSkinSize(Fin, 8, 8) });
        session.Open(Plane);
        session.Document!.Begin(new PaintBrush(PaintLayer.Paint, 1, 2, 3));
        session.Document.Line(new PaintTarget(Fin), 1, 1, 6, 6);
        session.Document.End();
        session.Changed();
        var job = session.Snapshot();
        Assert.Contains(Fin, job.Planes[Plane].Skins.Keys);
        Assert.True(session.Unsaved);
        Assert.DoesNotContain(Fin, store.Load(id).Planes[Plane].Skins.Keys);
    }

    private static string[] Files(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();

    private static PaintBitmap? Patterns(string pattern, string skin) => (pattern, skin) switch
    {
        ("FORTUNE", Wing) => Noise(16, 8, 2),
        ("FORTUNE", Fin) => Noise(8, 8, 3),
        _ => null,
    };

    // The wing painted, with a surface's own copy over it, and the fin left alone.
    private static PaintJob Job(int scale)
    {
        var job = new PaintJob { Name = "Shark", Scale = scale, Colors = new[] { new byte[] { 200, 20, 20 }, new byte[] { 20, 20, 90 }, new byte[] { 240, 240, 240 } } };
        var plane = job.Planes[Plane] = new PaintJobPlane();
        var wing = plane.Skins[Wing] = new PaintJobSkin(16, 8);
        wing.Layers[PaintLayer.Paint] = Square(1);
        wing.Layers[PaintLayer.Shading] = Square(2);
        wing.Surfaces[Top] = new SortedDictionary<PaintLayer, PaintImage> { [PaintLayer.Zones] = Square(3) };
        return job;
    }

    private static PaintImage Square(int seed)
    {
        byte[] rgba = new byte[5 * 4 * 4];
        new Random(seed).NextBytes(rgba);
        return PaintImage.Edited(5, 4, rgba)!;
    }

    private static PaintBitmap Noise(int width, int height, int seed)
    {
        var random = new Random(seed);
        byte[] Bytes(int count)
        {
            byte[] bytes = new byte[count];
            random.NextBytes(bytes);
            return bytes;
        }

        int n = width * height;
        return new PaintBitmap { Width = width, Height = height, Shading = Bytes(3 * n), Slot1 = Bytes(n), Slot2 = Bytes(n), Slot3 = Bytes(n), Overlay = Bytes(4 * n), HasOverlay = true };
    }

    private static void Same(PaintBitmap want, PaintBitmap got)
    {
        Assert.Equal((want.Width, want.Height, want.HasOverlay), (got.Width, got.Height, got.HasOverlay));
        foreach (var (a, b) in new[] { (want.Shading, got.Shading), (want.Slot1, got.Slot1), (want.Slot2, got.Slot2), (want.Slot3, got.Slot3), (want.Overlay!, got.Overlay!) })
        {
            Assert.True(a.AsSpan().SequenceEqual(b));
        }
    }

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
}
