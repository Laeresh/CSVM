using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using Xunit;

namespace CSVM.Tests;

/// <summary>The paint job file over synthetic skins: the round trip, the rebuilt skin, the fixed filters and the
/// hash. Also what a save leaves behind, and what is refused.</summary>
[Trait("Tier", "Quick")]
public class PaintJobTests
{
    private const string Plane = "player_test";
    private const string Wing = "tst_wing";
    private const string Copy = "wing-l_top";

    private static readonly PaintBitmap Base = Synthetic(8, 4);

    [Theory]
    [InlineData("job")]
    [InlineData("job.zip")]
    public void AJobComesBackUnchanged(string name)
    {
        string path = Path.Combine(TestData.TempDir(), name);
        var job = Job(4);

        PaintJobFile.Save(job, path);
        var read = PaintJobFile.Load(path);

        Assert.Equal(("Black Tulip", 4), (read.Name, read.Scale));
        Assert.Equal(job.Colors, read.Colors);
        Assert.Equal(new[] { 21, -1, 7 }, read.Decals);
        Assert.Equal(new[] { "player_other", Plane }, read.Planes.Keys);
        Assert.True(read.Planes["player_other"].Blank);
        var plane = read.Planes[Plane];
        Assert.Equal("FORTUNE", plane.Base);
        var skin = plane.Skins[Wing];
        Assert.Equal((8, 4), (skin.Width, skin.Height));
        Assert.Equal(new[] { PaintLayer.Zones, PaintLayer.Erase, PaintLayer.Paint, PaintLayer.Shading }, skin.Layers.Keys);
        Assert.Equal(new[] { Copy }, skin.Surfaces.Keys);
        Assert.Equal(job.Planes[Plane].Skins[Wing].Layers[PaintLayer.Paint].Rgba(), skin.Layers[PaintLayer.Paint].Rgba());
        var item = Assert.Single(plane.Items);
        Assert.Equal(("hologram", PaintLayer.Paint), (item.Kind, item.Layer));
        Assert.Equal("""{"text":"Ä","turn":1.50}""", Compact(item.Data!.Value));
        Assert.Equal(job.Planes[Plane].Items[0].Image!.Rgba(), item.Image!.Rgba());
        Assert.Equal((Wing, Copy), (item.Drawn[1].Skin, item.Drawn[1].Surface));
        Assert.Equal(PaintJobFile.HashOf(job, Plane), PaintJobFile.HashOf(read, Plane));
        foreach (string? surface in new[] { null, Copy })
        {
            Same(Rebuilt(job, surface), Rebuilt(read, surface));
        }
    }

    [Fact]
    public void AnUneditedJobHoldsNoPictureAndRebuildsTheBaseByteForByte()
    {
        string path = Path.Combine(TestData.TempDir(), "job");
        var job = new PaintJob { Name = "Plain", Scale = 1 };
        job.Planes[Plane] = new PaintJobPlane();
        job.Planes[Plane].Skins[Wing] = new PaintJobSkin(8, 4);

        PaintJobFile.Save(job, path);
        var rebuilt = Rebuilt(PaintJobFile.Load(path), null);

        Assert.Equal(new[] { "job.json" }, Directory.GetFiles(path, "*", SearchOption.AllDirectories).Select(Path.GetFileName));
        Same(Base, rebuilt);
        Assert.Null(Rebuilt(job, Copy));
        Assert.Null(PaintJobSkins.Skin(job, "player_absent", Wing, null, Patterns));
        Assert.Null(PaintJobSkins.Skin(job, Plane, "tst_absent", null, Patterns));

        // At 1x the scaling itself keeps every byte, the colour under the artwork's alpha 0 too.
        Same(Base, PaintJobSkins.Scaled(Base, 1, 1));
    }

    [Fact]
    public void AnUntouchedLayerMakesNoPicture_AndColourUnderAlphaZeroIsDropped()
    {
        var rgba = new byte[4 * 2 * 4];
        rgba.AsSpan().Fill(9);
        for (int i = 3; i < rgba.Length; i += 4)
        {
            rgba[i] = 0;
        }

        Assert.Null(PaintImage.Edited(4, 2, rgba));

        rgba[(5 * 4) + 3] = 255;
        rgba[(7 * 4) + 3] = 1;
        var image = PaintImage.Edited(4, 2, rgba)!;

        Assert.Equal((1, 1, 3, 1), (image.X, image.Y, image.Width, image.Height));
        Assert.Equal(new byte[] { 9, 9, 9, 255, 0, 0, 0, 0, 9, 9, 9, 1 }, image.Rgba());
    }

    /// <summary>⚠ These numbers are the format. A change here changes the look of every saved job.</summary>
    [Fact]
    public void TheFiltersAreFixed()
    {
        var two = new PaintBitmap
        {
            Width = 2,
            Height = 1,
            Shading = new byte[] { 0, 100, 10, 200, 100, 20 },
            Slot1 = new byte[] { 255, 0 },
            Slot2 = new byte[] { 0, 255 },
            Slot3 = new byte[] { 7, 9 },
            Overlay = new byte[] { 50, 60, 70, 255, 1, 2, 3, 0 },
            HasOverlay = true,
        };

        var four = PaintJobSkins.Scaled(two, 4, 1);

        Assert.Equal(new byte[] { 0, 0, 25, 75, 125, 175, 200, 200 }, Every(four.Shading, 3, 0));
        Assert.Equal(new byte[] { 10, 10, 11, 14, 16, 19, 20, 20 }, Every(four.Shading, 3, 2));
        Assert.Equal(new byte[] { 255, 255, 223, 159, 96, 32, 0, 0 }, four.Slot1);
        Assert.Equal(new byte[] { 0, 0, 32, 96, 159, 223, 255, 255 }, four.Slot2);
        Assert.Equal(new byte[] { 7, 7, 7, 8, 8, 9, 9, 9 }, four.Slot3);
        Assert.Equal(new byte[] { 255, 255, 223, 159, 96, 32, 0, 0 }, Every(four.Overlay!, 4, 3));
        Assert.Equal(new byte[] { 50, 50, 50, 50, 50, 50, 0, 0 }, Every(four.Overlay!, 4, 0));

        // Amounts that sum to 255 may round to 256, never more. The tint reads each on its own.
        two.Slot1 = new byte[] { 4, 0 };
        two.Slot2 = new byte[] { 0, 4 };
        two.Slot3 = new byte[] { 251, 251 };
        var rounded = PaintJobSkins.Scaled(two, 4, 1);
        Assert.Equal((4, 1, 251), (rounded.Slot1[2], rounded.Slot2[2], rounded.Slot3[2]));

        // A whole skin, different on both axes as the Fury's fuselage needs.
        Assert.Equal("f4abaa595e1e0b2c", Digest(PaintJobSkins.Scaled(Base, 4, 8)));
    }

    [Fact]
    public void LayersLieWhereTheyWerePaintedAndFollowTheTouchedAmount()
    {
        var job = Empty(1);
        var skin = job.Planes[Plane].Skins[Wing];
        skin.Layers[PaintLayer.Zones] = Dot(3, 0, 10, 20, 30, 255);
        skin.Layers[PaintLayer.Shading] = Dot(3, 0, 0, 0, 0, 128);
        skin.Layers[PaintLayer.Erase] = Dot(0, 3, 0, 0, 0, 255);
        skin.Layers[PaintLayer.Paint] = Dot(5, 1, 200, 100, 50, 255);

        var bm = Rebuilt(job, null)!;

        // Row 0 of a picture is the .BM's last.
        int top = (3 * 8) + 3;
        Assert.Equal((10, 20, 30), (bm.Slot1[top], bm.Slot2[top], bm.Slot3[top]));
        Assert.Equal(PlanePainter.Div255(127 * Base.Shading[top * 3]), bm.Shading[top * 3]);
        Assert.Equal(0, bm.Overlay![3]);
        Assert.Equal(new byte[] { 200, 100, 50, 255 }, bm.Overlay.AsSpan(((2 * 8) + 5) * 4, 4).ToArray());
        Assert.Equal(1, Enumerable.Range(0, 32).Count(i => bm.Slot1[i] != Base.Slot1[i]));
        Assert.Equal(Digest(Synthetic(8, 4)), Digest(Base));
    }

    [Fact]
    public void ASurfaceLiesOverItsSkinAndLeavesTheSkinAlone()
    {
        var job = Empty(2);
        var skin = job.Planes[Plane].Skins[Wing];
        skin.Layers[PaintLayer.Paint] = Dot(0, 0, 255, 0, 0, 255, 2);
        var plain = Rebuilt(job, null)!;
        skin.Surfaces[Copy] = new SortedDictionary<PaintLayer, PaintImage> { [PaintLayer.Paint] = Dot(1, 0, 0, 255, 0, 255, 2) };

        var copy = Rebuilt(job, Copy)!;

        Same(plain, Rebuilt(job, null));
        int top = 7 * 16 * 4;
        Assert.Equal(new byte[] { 255, 0, 0, 255, 0, 255, 0, 255 }, copy.Overlay.AsSpan(top, 8).ToArray());
        Assert.Equal(plain.Shading, copy.Shading);
    }

    [Fact]
    public void HalfCoveringPaintBlendsAsTwoCoatsWould()
    {
        var bm = new PaintBitmap { Width = 1, Height = 1, Shading = new byte[3], Slot1 = new byte[1], Slot2 = new byte[1], Slot3 = new byte[1] };

        PaintJobSkins.Apply(bm, PaintLayer.Paint, PaintImage.Edited(1, 1, new byte[] { 200, 0, 0, 128 })!);
        PaintJobSkins.Apply(bm, PaintLayer.Paint, PaintImage.Edited(1, 1, new byte[] { 0, 200, 0, 128 })!);

        Assert.Equal(new byte[] { 66, 134, 0, 192 }, bm.Overlay);
    }

    [Fact]
    public void ABlankStartKeepsOnlyTheShading()
    {
        var job = Empty(1);
        job.Planes[Plane].Blank = true;
        var untouched = Rebuilt(job, null)!;
        job.Planes[Plane].Skins[Wing].Layers[PaintLayer.Zones] = Dot(0, 0, 255, 0, 0, 255);

        foreach (var bm in new[] { untouched, Rebuilt(job, null)! })
        {
            Assert.Equal(Base.Shading, bm.Shading);
            Assert.False(bm.HasOverlay);
            Assert.True(bm.Slot1.Concat(bm.Slot2).Concat(bm.Slot3).Count(b => b != 0) <= 1);
        }
    }

    [Fact]
    public void TheGridIsTheTexturesWhateverSizeTheBasePatternShips()
    {
        var job = Empty(2);
        job.Planes[Plane].Skins[Wing].Layers[PaintLayer.Paint] = Dot(0, 0, 1, 2, 3, 255, 2);

        var small = PaintJobSkins.Skin(job, Plane, Wing, null, (_, _) => Synthetic(8, 2))!;
        var same = PaintJobSkins.Skin(job, Plane, Wing, null, (_, _) => Synthetic(8, 4))!;
        var odd = Synthetic(3, 4);

        Assert.Equal((16, 8), (small.Width, small.Height));
        Assert.Equal((16, 8), (same.Width, same.Height));
        Assert.Same(odd, PaintJobSkins.Skin(job, Plane, Wing, null, (_, _) => odd));
    }

    [Fact]
    public void TheHashCoversOnePlanesLookAlone()
    {
        var job = Job(4);
        string hash = PaintJobFile.HashOf(job, Plane);

        Assert.Equal(hash, PaintJobFile.HashOf(PaintJobFile.FromZip(PaintJobFile.ToZip(job)), "PLAYER_TEST"));
        job.Name = "Renamed";
        job.Decals = null;
        job.Planes.Remove("player_other");
        Assert.Equal(hash, PaintJobFile.HashOf(job, Plane));

        job.Planes[Plane].Skins[Wing].Surfaces[Copy][PaintLayer.Paint] = Dot(0, 0, 1, 1, 1, 255, 4);
        Assert.NotEqual(hash, PaintJobFile.HashOf(job, Plane));

        // Without pictures, so no PNG coder has a say: every machine must get this one.
        Assert.Equal("73faa64d5f6ff0c238b6f14d53764c51e12eebb0d4c349d78bd121c351c938ef", PaintJobFile.HashOf(Empty(4), Plane));
    }

    [Fact]
    public void ASaveReplacesTheOldVersionLastAndSweepsOnlyItsOwnPictures()
    {
        string path = Path.Combine(TestData.TempDir(), "job");
        PaintJobFile.Save(Job(4), path);
        string images = Path.Combine(path, "images");
        File.WriteAllText(Path.Combine(images, "mine.png"), "x");
        int before = Directory.GetFiles(images).Length;

        // A job that would not load writes nothing and takes nothing away.
        var bad = Job(4);
        bad.Planes[Plane].Items[0].Kind = "No Such Form";
        Assert.Throws<InvalidDataException>(() => PaintJobFile.Save(bad, path));
        Assert.Equal(before, Directory.GetFiles(images).Length);
        Assert.Equal("Black Tulip", PaintJobFile.Load(path).Name);

        // A save stopped before job.json leaves a stray picture; the old job still reads whole.
        var edited = PaintJobFile.Load(path);
        File.WriteAllBytes(Path.Combine(images, new string('a', 64) + ".png"), new byte[4]);
        File.WriteAllBytes(Path.Combine(images, new string('b', 64) + ".png.tmp"), new byte[4]);
        Assert.NotNull(PaintJobFile.Load(path).Planes[Plane].Skins[Wing].Layers[PaintLayer.Paint].Rgba());

        // Saving over the folder the pictures are read from.
        edited.Planes[Plane].Items.Clear();
        edited.Planes[Plane].Skins[Wing].Layers.Remove(PaintLayer.Shading);
        PaintJobFile.Save(edited, path);
        var left = Directory.GetFiles(images).Select(Path.GetFileName).ToList();
        Assert.Contains("mine.png", left);
        Assert.Equal(5, left.Count);
        Same(Rebuilt(edited, Copy), Rebuilt(PaintJobFile.Load(path), Copy));
    }

    [Fact]
    public void APictureChangedOnDiskIsLeftOutAndNeverThrows()
    {
        string path = Path.Combine(TestData.TempDir(), "job");
        PaintJobFile.Save(Job(1), path);
        var job = PaintJobFile.Load(path);
        foreach (string file in Directory.GetFiles(Path.Combine(path, "images")))
        {
            byte[] bytes = File.ReadAllBytes(file);
            bytes[^20] ^= 1;
            File.WriteAllBytes(file, bytes);
        }

        Assert.Equal(Base.Slot1, Rebuilt(job, null)!.Slot1);
        Assert.Throws<InvalidDataException>(() => PaintJobFile.Save(job, path));
    }

    [Theory]
    [InlineData("\"format\": 1", "\"format\": 2, \"later\": 0", "not format 1")]
    [InlineData("\"scale\": 4", "\"scale\": 3", "scale is not 1, 2 or 4")]
    [InlineData("\"scale\": 4", "\"scale\": 4, \"later\": []", "unknown key later")]
    [InlineData("\"scale\": 4", "\"scale\": 4, \"factions\": []", "factions is not an object")]
    [InlineData("\"scale\": 4", "\"scale\": 4, \"factions\": { \"british\": 1 }", "faction british is not an object")]
    [InlineData("\"scale\": 4", "\"scale\": 4, \"factions\": { \" \": {} }", "a name in factions is not")]
    [InlineData("\"scale\": 4", "\"scale\": 4, \"factions\": { \"british\": {}, \"british\": {} }", "british is given twice")]
    [InlineData("\"scale\": 4", "\"scale\": 4, \"factions\": { \"british\": { \"pattern\": \"x\" } }", "unknown key pattern in faction british")]
    [InlineData("\"scale\": 4", "\"scale\": 4, \"factions\": { \"british\": { \"colors\": [[1, 2, 3]] } }", "faction british colors is not three colours")]
    [InlineData("\"scale\": 4", "\"scale\": 4, \"factions\": { \"british\": { \"colors\": [[1, 2, 3], [1, 2, 256], [1, 2, 3]] } }", "from 0 to 255")]
    [InlineData("\"scale\": 4", "\"scale\": 4, \"factions\": { \"british\": { \"decals\": [0, 0, 50] } }", "from -1 to 49")]
    [InlineData("\"Black Tulip\"", "\"\\ud800\"", "not readable")]
    [InlineData("\"Black Tulip\"", "\"a\\u0000\"", "name is not a text")]
    [InlineData("wing-l_top", "Wing", "surface Wing is not")]
    [InlineData("wing-l_top", "../x", "surface ../x is not")]
    [InlineData("\"hologram\"", "\"a b\"", "kind a b is not")]
    [InlineData("\"size\": [8, 4]", "\"size\": [2048, 4]", "size is not 2 whole numbers from 1 to 1024")]
    [InlineData("\"size\": [8, 4]", "\"size\": [1024, 1024]", "finished skins hold more than")]
    [InlineData("\"size\": [8, 4]", "\"size\": [4, 4]", "reaches outside 16x16")]
    [InlineData("\"skin\": \"tst_wing\"", "\"skin\": \"tst_fin\"", "which the plane's skins do not list")]
    [InlineData("\"file\": \"", "\"file\": \"../", "is no SHA-256")]
    [InlineData("\"layer\": \"paint\"", "\"layer\": \"erase\"", "is not zones, paint or shading")]
    [InlineData("\"zones\"", "\"zone\"", "unknown key zone")]
    public void ABadDefinitionIsRefusedWithItsReason(string find, string put, string reason)
    {
        var files = Files(Job(4));
        string text = Encoding.UTF8.GetString(files["job.json"]).Replace("\r\n", "\n");

        // The writer puts each number of a list on its own line.
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\[\s+(-?\d+),\s+(-?\d+)\s+\]", "[$1, $2]");
        Assert.Contains(find, text);
        if (put.Contains("1024, 1024"))
        {
            // Many copies of a skin that would fit alone.
            string many = string.Concat(Enumerable.Range(0, 8).Select(i => $"\"s{i}\": {{}}, "));
            text = text.Replace("\"surfaces\": {", "\"surfaces\": {" + many);
        }

        files["job.json"] = Encoding.UTF8.GetBytes(text.Replace(find, put));

        var e = Assert.Throws<InvalidDataException>(() => PaintJobFile.FromZip(Zip(files)));

        Assert.Contains(reason, e.Message);
    }

    [Fact]
    public void APictureIsJudgedByItsHeaderBeforeItIsDecoded()
    {
        var job = Empty(4);
        job.Planes[Plane].Skins[Wing].Layers[PaintLayer.Paint] = Dot(0, 0, 1, 2, 3, 255, 4);
        var files = Files(job);
        string name = files.Keys.Single(k => k != "job.json");

        // A header that lies about its size, and a file that is no PNG at all.
        byte[] huge = (byte[])files[name].Clone();
        huge[16] = 0x40;
        Assert.Contains("not 1x1", Refused(files, name, huge));
        Assert.Contains("no 8-bit RGB or RGBA PNG", Refused(files, name, new byte[100]));
        Assert.Contains("is missing", Refused(files, name, null));

        // A second header after the one that was judged.
        Assert.Null(PngImage.Decode(Splice(files[name], 33, files[name][8..33])));
        Assert.Null(PngImage.ReadSize(files[name].AsSpan(0, 32)));
    }

    [Fact]
    public void AZipIsReadUnderOneTopFolderAndRefusedWhenAPathLeavesIt()
    {
        var files = Files(Job(4));

        var nested = PaintJobFile.FromZip(Zip(files.ToDictionary(f => "top/" + f.Key, f => f.Value)));
        Assert.Equal(PaintJobFile.HashOf(Job(4), Plane), PaintJobFile.HashOf(nested, Plane));
        Assert.NotNull(nested.Planes[Plane].Skins[Wing].Layers[PaintLayer.Paint].Rgba());

        foreach (string bad in new[] { "../evil.png", "images/../../evil.png", "/evil.png", "C:/evil.png", "..\\evil.png" })
        {
            var e = Assert.Throws<InvalidDataException>(() => PaintJobFile.FromZip(Zip(new Dictionary<string, byte[]>(files) { [bad] = new byte[1] })));
            Assert.Contains("leaves the job's folder", e.Message);
        }

        var crowd = Enumerable.Range(0, PaintJobFile.MaxZipEntries).ToDictionary(i => $"f{i}", _ => Array.Empty<byte>());
        crowd["job.json"] = files["job.json"];
        Assert.Throws<InvalidDataException>(() => PaintJobFile.FromZip(Zip(crowd)));
        Assert.Throws<InvalidDataException>(() => PaintJobFile.FromZip(Zip(new() { ["job.json"] = new byte[PaintJobFile.MaxDefinitionBytes + 1] })));
        Assert.Throws<InvalidDataException>(() => PaintJobFile.FromZip(new byte[50]));
    }

    [Fact]
    public void TheFolderListsTheGoodJobsAndWhyTheOthersAreLeftOut()
    {
        string folder = PaintJobs.FolderIn(TestData.TempDir());
        Assert.Empty(PaintJobs.Open(folder).Jobs);
        PaintJobFile.Save(Job(1), Path.Combine(folder, "rose.zip"));
        PaintJobFile.Save(Job(1), Path.Combine(folder, "Tulip"));
        PaintJobFile.Save(Job(1), Path.Combine(folder, "tulip.zip"));
        File.WriteAllText(Path.Combine(folder, "broken.zip"), "x");
        Directory.CreateDirectory(Path.Combine(folder, "empty"));
        File.WriteAllText(Path.Combine(folder, "readme.txt"), "x");

        var jobs = PaintJobs.Open(folder);

        Assert.Equal(new[] { "rose", "Tulip" }, jobs.Jobs.Keys);
        Assert.True(jobs.Jobs.ContainsKey("TULIP"));
        Assert.Equal(new[] { "broken", "empty", "tulip" }, jobs.Skipped.Select(s => s.Id));
        Assert.Contains("no job.json", jobs.Skipped[1].Reason);
        Assert.Contains("taken", jobs.Skipped[2].Reason);
    }

    // A job with every part of the format in use.
    [Fact]
    public void ASkinOfItsOwnScaleComesBackAndRebuildsAtIt()
    {
        var job = Empty(4);
        var skin = job.Planes[Plane].Skins[Wing];
        skin.Scale = 8;
        skin.Layers[PaintLayer.Paint] = Noise(8, 3);
        string before = PaintJobFile.HashOf(job, Plane);

        var read = PaintJobFile.FromZip(Zip(Files(job)));

        Assert.Equal((4, 8), (read.Scale, read.Planes[Plane].Skins[Wing].Scale));
        Assert.Equal(before, PaintJobFile.HashOf(read, Plane));
        Assert.Equal((64, 32), (Rebuilt(read, null)!.Width, Rebuilt(read, null)!.Height));
        skin.Scale = null;
        Assert.NotEqual(before, PaintJobFile.HashOf(job, Plane));
    }

    [Fact]
    public void ASkinScaleOtherThanOneTwoFourOrEightIsRefused()
    {
        var files = Files(Job(4));
        string text = Encoding.UTF8.GetString(files["job.json"]);
        files["job.json"] = Encoding.UTF8.GetBytes(text.Replace("\"size\":", "\"scale\": 3, \"size\":"));

        var e = Assert.Throws<InvalidDataException>(() => PaintJobFile.FromZip(Zip(files)));

        Assert.Contains("scale is not 1, 2, 4 or 8", e.Message);
    }

    [Fact]
    public void ASkinRescaledUpAndBackDownKeepsItsPaintAndItsPlacedItems()
    {
        var job = Job(4);
        var plane = job.Planes[Plane];
        var flat = new PaintPlacing(PaintItemKind.Rectangle) { On = new PaintTarget(Wing), At = new(10f, 6f), Size = new(4f, 2f), Width = 3 };
        plane.Items.Add(flat.Write(new[] { new PaintPiece(Wing, null, Dot(5, 1, 1, 2, 3, 255, 4)) }));

        var up = plane.Rescaled(Wing, 4, 8, jobScale: 4);
        var back = up.Rescaled(Wing, 8, 4, jobScale: 4);

        Assert.Equal(8, up.Skins[Wing].Scale);
        Assert.Null(back.Skins[Wing].Scale);
        var paint = up.Skins[Wing].Layers[PaintLayer.Paint];
        Assert.Equal((64, 32), (paint.Width, paint.Height));
        var placed = PaintPlacing.Read(up.Items[^1])!;
        Assert.Equal((new Godot.Vector2(20f, 12f), new Godot.Vector2(8f, 4f), 6), (placed.At, placed.Size, placed.Width));
        foreach (var (layer, image) in plane.Skins[Wing].Layers)
        {
            Assert.Equal(image.Rgba(), back.Skins[Wing].Layers[layer].Rgba());
        }

        Assert.Equal(plane.Skins[Wing].Surfaces[Copy][PaintLayer.Paint].Rgba(), back.Skins[Wing].Surfaces[Copy][PaintLayer.Paint].Rgba());
        Assert.Equal(plane.Items[0].Drawn[0].Image.Rgba(), back.Items[0].Drawn[0].Image.Rgba());
        Assert.Equal(PaintPlacing.Read(plane.Items[^1]), PaintPlacing.Read(back.Items[^1]));
    }

    private static PaintJob Job(int scale)
    {
        var job = Empty(scale);
        job.Name = "Black Tulip";
        job.Colors = new[] { new byte[] { 1, 2, 3 }, new byte[] { 4, 5, 6 }, new byte[] { 253, 254, 255 } };
        job.Decals = new[] { 21, -1, 7 };
        job.Planes["player_other"] = new PaintJobPlane { Base = "HUGHES", Blank = true };
        var plane = job.Planes[Plane];
        var skin = plane.Skins[Wing];
        skin.Layers[PaintLayer.Zones] = Noise(scale, 1);
        skin.Layers[PaintLayer.Erase] = Noise(scale, 2);
        skin.Layers[PaintLayer.Paint] = Noise(scale, 3);
        skin.Layers[PaintLayer.Shading] = Noise(scale, 4);
        skin.Surfaces[Copy] = new SortedDictionary<PaintLayer, PaintImage> { [PaintLayer.Paint] = Noise(scale, 5) };
        using var data = JsonDocument.Parse("""{ "text": "\u00c4", "turn": 1.50 }""");
        var item = new PaintItem { Kind = "hologram", Image = PaintImage.Picture(3, 2, new byte[24]), Data = data.RootElement.Clone() };
        item.Drawn.Add(new PaintPiece(Wing, null, Dot(2, 2, 9, 8, 7, 200, scale)));
        item.Drawn.Add(new PaintPiece(Wing, Copy, Dot(3, 2, 7, 8, 9, 200, scale)));
        plane.Items.Add(item);
        return job;
    }

    private static PaintJob Empty(int scale)
    {
        var job = new PaintJob { Name = "Empty", Scale = scale };
        job.Planes[Plane] = new PaintJobPlane();
        job.Planes[Plane].Skins[Wing] = new PaintJobSkin(8, 4);
        return job;
    }

    private static PaintBitmap? Patterns(string pattern, string skin) => pattern == "FORTUNE" && skin == Wing ? Base : null;

    private static PaintBitmap? Rebuilt(PaintJob job, string? surface) => PaintJobSkins.Skin(job, Plane, Wing, surface, Patterns);

    private static PaintBitmap Synthetic(int w, int h)
    {
        byte[] Fill(int count, int step) => Enumerable.Range(0, count).Select(i => (byte)((i * step) + 11)).ToArray();
        return new PaintBitmap
        {
            Width = w,
            Height = h,
            Shading = Fill(w * h * 3, 37),
            Slot1 = Fill(w * h, 41),
            Slot2 = Fill(w * h, 43),
            Slot3 = Fill(w * h, 47),
            Overlay = Fill(w * h * 4, 53).Select((b, i) => i % 4 == 3 && b < 90 ? (byte)0 : b).ToArray(),
            HasOverlay = true,
        };
    }

    private static PaintImage Dot(int x, int y, byte r, byte g, byte b, byte a, int scale = 1)
    {
        var rgba = new byte[8 * scale * 4 * scale * 4];
        new[] { r, g, b, a }.CopyTo(rgba, ((y * 8 * scale) + x) * 4);
        return PaintImage.Edited(8 * scale, 4 * scale, rgba)!;
    }

    private static PaintImage Noise(int scale, int seed)
    {
        var rgba = new byte[8 * scale * 4 * scale * 4];
        new Random(seed).NextBytes(rgba);
        return PaintImage.Edited(8 * scale, 4 * scale, rgba)!;
    }

    private static void Same(PaintBitmap? expected, PaintBitmap? actual)
    {
        Assert.NotNull(expected);
        Assert.NotNull(actual);
        Assert.Equal((expected!.Width, expected.Height, expected.HasOverlay), (actual!.Width, actual.Height, actual.HasOverlay));
        Assert.Equal(Digest(expected), Digest(actual));
    }

    private static string Digest(PaintBitmap bm) => Convert.ToHexString(SHA256.HashData(
        bm.Shading.Concat(bm.Slot1).Concat(bm.Slot2).Concat(bm.Slot3).Concat(bm.Overlay ?? Array.Empty<byte>()).ToArray())).ToLowerInvariant()[..16];

    private static byte[] Every(byte[] data, int step, int from) => data.Where((_, i) => i % step == from).ToArray();

    private static string Compact(JsonElement element) => JsonSerializer.Serialize(element, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private static Dictionary<string, byte[]> Files(PaintJob job)
    {
        using var zip = new ZipArchive(new MemoryStream(PaintJobFile.ToZip(job)));
        return zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        });
    }

    private static byte[] Zip(Dictionary<string, byte[]> files)
    {
        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        return bytes.ToArray();
    }

    private static string Refused(Dictionary<string, byte[]> files, string name, byte[]? content)
    {
        var changed = new Dictionary<string, byte[]>(files);
        changed.Remove(name);
        if (content != null)
        {
            changed[name] = content;
        }

        return Assert.Throws<InvalidDataException>(() => PaintJobFile.FromZip(Zip(changed))).Message;
    }

    private static byte[] Splice(byte[] data, int at, byte[] extra) => data[..at].Concat(extra).Concat(data[at..]).ToArray();
}
