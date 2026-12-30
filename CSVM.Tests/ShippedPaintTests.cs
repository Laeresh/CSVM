using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CSVM.Mech3.Paint;
using CSVM.Session.Career;
using CSVM.Session.Roster;
using CSVM.UI.Paint;
using Xunit;

namespace CSVM.Tests;

/// <summary>The paint jobs the game ships and the factions that wear them, over made-up jobs in a made-up source checkout. The
/// repository's own table and jobs are only read.</summary>
public sealed class ShippedPaintTests : IDisposable
{
    private const string Fury = "player_fury";
    private const string Uncovered = "player_pfighter";
    private const string Skin = "tst_wing";
    private const int Size = 32;

    private readonly PaintJobs _before = PaintJobs.Shipped;
    private readonly string _root = TestData.TempDir();
    private readonly ShippedPaint _shipped;

    public ShippedPaintTests()
    {
        _shipped = new ShippedPaint(_root);
        Directory.CreateDirectory(_shipped.Jobs);
        File.Copy(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_factions.json"), _shipped.FactionsFile);
    }

    internal static string Repository => Path.Combine(TestData.RepoRoot, "CSVM", "data", "paint_jobs");

    public void Dispose()
    {
        // Wearing a job reads its files on another thread, which would keep the folder from going.
        foreach (string job in PaintJobs.Shipped.Jobs.Keys)
        {
            PaintJobs.Shipped.Prepare(job, Fury).ContinueWith(_ => { }).Wait();
        }

        PaintJobs.Shipped = _before;
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void AFactionWearsItsShippedJobWhereItCoversThePlane_AndFortuneElsewhere()
    {
        Ship("stripes", Job());
        var paint = new FactionPaint { Pattern = "Stripes", Colors = { new[] { 1, 2, 3 }, new[] { 4, 5, 6 }, new[] { 7, 8, 9 } } };

        var worn = paint.Scheme(Fury, _ => null);
        Assert.Equal("shipped:stripes", worn.PaintJob);
        Assert.NotNull(worn.SurfacePaint!(Skin, null));
        Assert.Equal(new[] { 4, 5, 6 }, new[] { worn.Color2.R8, worn.Color2.G8, worn.Color2.B8 });

        foreach (var missing in new[] { paint.Scheme(Uncovered, _ => null), new FactionPaint { Pattern = "no-such-job", Colors = paint.Colors }.Scheme(Fury, _ => null) })
        {
            Assert.Null(missing.SurfacePaint?.Invoke(Skin, null));
            Assert.Equal("fortune", missing.WhereMissing);
            Assert.False(FactionPaint.IsPattern(missing.Pattern));
        }
    }

    [Fact]
    public void ADamagedShippedJobIsLeftOut_AndTheOthersStay()
    {
        Ship("stripes", Job());
        Ship("broken", Job());
        Ship("headless", Job());
        File.WriteAllBytes(Directory.GetFiles(Path.Combine(_shipped.Jobs, "broken", "images"))[0], new byte[40]);
        File.Delete(Path.Combine(_shipped.Jobs, "headless", PaintJobFile.DefinitionFile));
        PaintJobs.Shipped = Opened();

        Assert.Equal(new[] { "stripes" }, PaintJobs.Shipped.Jobs.Keys);
        Assert.Equal(new[] { "broken", "headless" }, PaintJobs.Shipped.Skipped.Select(s => s.Id));
        Assert.Null(new FactionPaint { Pattern = "broken" }.Scheme(Fury, _ => null).SurfacePaint?.Invoke(Skin, null));
        Assert.Empty(PaintJobs.OpenShipped(folder: Path.Combine(_root, "nowhere")).Jobs);
    }

    [Fact]
    public void AnIdIsTheFactionsInTheShippedListAndThePlayersInHis_AndAPatternsNameIsThePatterns()
    {
        Ship("both", Job());
        Ship("BRITISH", Job());
        string mods = Path.Combine(_root, "mods");
        PaintJobFile.Save(Job(), Path.Combine(mods, "both"));
        var players = PaintJobs.Open(mods, Pattern);

        var faction = new FactionPaint { Pattern = "both" }.Scheme(Fury, _ => null);
        var own = players.Wear(faction.Copy(), "both", Fury);
        Assert.Equal(new[] { "shipped:both", "both" }, new[] { faction.PaintJob, own.PaintJob });
        Assert.NotEqual(AiAirframePool.KeyFor(Fury, faction), AiAirframePool.KeyFor(Fury, own));
        players.Prepare("both", Fury).Wait();

        Assert.Null(new FactionPaint { Pattern = "british" }.Scheme(Fury, _ => null).PaintJob);
        Assert.Equal((PaintJobs.Shipped, "both"), PaintJobs.Named("shipped:both"));
        Assert.Equal((PaintJobs.Current, "both"), PaintJobs.Named("both"));
    }

    [Theory]
    [InlineData("\r\n", false)]
    [InlineData("\n", true)]
    public void AssigningChangesTheFactionsPaintAlone(string newline, bool marked)
    {
        string table = File.ReadAllText(_shipped.FactionsFile).ReplaceLineEndings(newline);
        File.WriteAllText(_shipped.FactionsFile, table, new UTF8Encoding(marked));
        var all = Factions.Parse(table).All;
        Assert.Contains(all, f => f.Paint != null);
        Assert.Contains(all, f => f.Paint == null);
        foreach (var faction in all)
        {
            byte[] before = File.ReadAllBytes(_shipped.FactionsFile);
            string id = _shipped.Assign("Stripes", Job(), faction.Id, NoPattern);
            byte[] after = File.ReadAllBytes(_shipped.FactionsFile);

            // One run of bytes differs, inside one line or as one added line.
            int same = before.Zip(after).TakeWhile(p => p.First == p.Second).Count();
            int tail = before.Reverse().Zip(after.Reverse()).TakeWhile(p => p.First == p.Second).Count();
            string put = Encoding.UTF8.GetString(after, same, Math.Max(0, after.Length - tail - same));
            Assert.Equal(faction.Paint == null ? 1 : 0, put.Count(c => c == '\n'));
            var now = Factions.Load(_shipped.FactionsFile);
            Assert.Equal(all.Count, now.All.Count);
            var paint = now.Of(faction.Id)!.Paint!;
            Assert.Equal("Stripes", id);
            Assert.Equal(id, paint.Pattern);
            Assert.Equal(new[] { 200, 30, 40 }, paint.Colors[0]);
            Assert.Equal(faction.Paint?.Decals ?? new List<int> { -1, -1, -1 }, paint.Decals);
            Assert.Equal(faction.Paint?.Pictures, paint.Pictures);
            Assert.Equal(faction.Paint?.AceOwnPaint == true, paint.AceOwnPaint);

            // The old paint back in its place is the old file again.
            byte[] back = faction.Paint is { } old ? ShippedPaint.WithPaint(after, faction.Id, old) : before;
            Assert.Equal(before, back);
        }

        // A row with its own pictures and an ace's marks keeps them.
        var marks = new FactionPaint { Pattern = "fortune", Colors = all[0].Paint?.Colors ?? Job().Colors.Select(c => Array.ConvertAll(c, v => (int)v)).ToList(), Decals = { 1, 2, 3 }, Pictures = new List<string?> { null, "my \"star\"" }, AceOwnPaint = true, AceOwnDecals = true };
        File.WriteAllBytes(_shipped.FactionsFile, ShippedPaint.WithPaint(File.ReadAllBytes(_shipped.FactionsFile), all[0].Id, marks));
        _shipped.Assign("Stripes", Job(), all[0].Id, NoPattern);
        var kept = Factions.Load(_shipped.FactionsFile).Of(all[0].Id)!.Paint!;
        Assert.Equal(marks.Pictures, kept.Pictures);
        Assert.Equal(marks.Decals, kept.Decals);
        Assert.True(kept.AceOwnPaint && kept.AceOwnDecals);

        Assert.Equal(marked, File.ReadAllBytes(_shipped.FactionsFile)[0] == 0xEF);
        Assert.Empty(ShippedPaintCheck.Faults(Path.Combine(_shipped.Jobs, "Stripes")));
    }

    [Fact]
    public void AnAssignmentThatFailsChangesNothing()
    {
        byte[] before = File.ReadAllBytes(_shipped.FactionsFile);
        var stolen = new PaintJob { Name = "Stolen", Scale = 1 };
        var skin = new PaintJobSkin(Size, Size);
        skin.Layers[PaintLayer.Paint] = Shown(Noise(), Noise().Shading);
        stolen.Planes[Fury] = new PaintJobPlane();
        stolen.Planes[Fury].Skins[Skin] = skin;

        Assert.Throws<InvalidDataException>(() => _shipped.Assign("hughes", Job(), "british", NoPattern));
        Assert.Throws<InvalidDataException>(() => _shipped.Assign("stripes", Job(), "no-such-faction", NoPattern));
        Assert.Contains("original game art", Assert.Throws<InvalidDataException>(() => _shipped.Assign("stolen", stolen, "british", Pattern)).Message);
        Assert.Equal(before, File.ReadAllBytes(_shipped.FactionsFile));
        Assert.Empty(Directory.GetFileSystemEntries(_shipped.Jobs));
    }

    [Fact]
    public void AnOriginalSkinIsFoundAtAnyScaleAndInTheJobsColours_AndPaintIsNot()
    {
        var bm = Noise();
        var tinted = PaintJobSkins.Scaled(bm, 2, 2);
        byte[] rgb = new byte[tinted.Width * tinted.Height * 3];
        for (int i = 0; i < tinted.Width * tinted.Height; i++)
        {
            (rgb[i * 3], rgb[(i * 3) + 1], rgb[(i * 3) + 2]) = tinted.Tinted(i, Job().Colors);
        }

        PaintJob With(PaintLayer layer, PaintImage image, int scale)
        {
            var job = new PaintJob { Name = "Test", Scale = scale, Colors = Job().Colors };
            job.Planes[Fury] = new PaintJobPlane();
            job.Planes[Fury].Skins[Skin] = new PaintJobSkin(Size, Size);
            job.Planes[Fury].Skins[Skin].Layers[layer] = image;
            return job;
        }

        string? Found(PaintJob job) => ShippedPaintCheck.OriginalPicture(job, new[] { "FORTUNE" }, Pattern);
        Assert.Equal($"{Fury} {Skin}", Found(With(PaintLayer.Shading, Shown(bm, bm.Shading), 1)));
        Assert.Equal($"{Fury} {Skin}", Found(With(PaintLayer.Paint, Shown(tinted, rgb), 2)));
        Assert.Null(Found(With(PaintLayer.Paint, Shown(bm, Enumerable.Repeat((byte)128, Size * Size * 3).ToArray()), 1)));
        Assert.Null(Found(Job()));
    }

    [Fact]
    public void AShippedFolderWithMoreThanTheJobIsAtFault()
    {
        var withItem = Job();
        withItem.Planes[Fury].Items.Add(new PaintItem { Kind = "decal", Layer = PaintLayer.Paint, Image = Stripes() });
        Ship("stripes", withItem);
        string folder = Path.Combine(_shipped.Jobs, "stripes"), definition = Path.Combine(folder, PaintJobFile.DefinitionFile);
        Assert.Empty(ShippedPaintCheck.Faults(folder));
        Assert.All(Directory.GetFiles(folder, "*", SearchOption.AllDirectories), f => Assert.True(f.EndsWith(".png.bin") || f.EndsWith("job.json"), f));

        // A checkout may change the line ends, nothing else.
        File.WriteAllText(definition, File.ReadAllText(definition).ReplaceLineEndings("\r\n"));
        Assert.Empty(ShippedPaintCheck.Faults(folder));
        File.WriteAllText(definition, File.ReadAllText(definition) + " ");
        Assert.Single(ShippedPaintCheck.Faults(folder));
        Ship("stripes", withItem);
        File.WriteAllBytes(Path.Combine(folder, "preview.png"), new byte[1]);
        Assert.Contains("preview.png", Assert.Single(ShippedPaintCheck.Faults(folder)));

        PaintJobFile.SaveShipped(withItem, Path.Combine(_shipped.Jobs, "item"));
        Assert.Contains("made from", Assert.Single(ShippedPaintCheck.Faults(Path.Combine(_shipped.Jobs, "item"))));

        // Colours a person cannot see.
        byte[] hidden = new byte[Size * Size * 4];
        (hidden[0], hidden[7]) = (9, 255);
        var secret = Job();
        secret.Planes[Fury].Skins[Skin].Layers[PaintLayer.Paint] = PaintImage.Picture(Size, Size, hidden);
        PaintJobFile.SaveShipped(secret, Path.Combine(_shipped.Jobs, "secret"));
        Assert.Contains("transparent", Assert.Single(ShippedPaintCheck.Faults(Path.Combine(_shipped.Jobs, "secret"))));
    }

    [Fact]
    public void EveryJobInTheRepositoryIsThePaintersWorkAlone()
    {
        if (!Directory.Exists(Repository))
        {
            return;
        }

        Assert.All(Directory.GetDirectories(Repository), d => Assert.Empty(ShippedPaintCheck.Faults(d)));
        if (TestData.DataRoot is not { } data)
        {
            return;
        }

        var patterns = PatternLibrary.Load(Extraction.RofFiles.For(data));
        Assert.All(PaintJobs.OpenShipped(folder: Repository).Jobs, j => Assert.Null(ShippedPaintCheck.OriginalPicture(j.Value, ShippedPaint.Originals, patterns.Skin)));
    }

    [Fact]
    public void ThePagesFourPicturesGiveThePlaneBackInAnyColours()
    {
        // Four texels with their own light, share of each colour and cover. The masks lie one over the next, the plate on top.
        var random = new Random(4);
        const int Texels = 64;
        byte[] black = new byte[Texels * 4];
        byte[][] white = { new byte[Texels * 4], new byte[Texels * 4], new byte[Texels * 4] };
        for (int i = 0; i < Texels; i++)
        {
            int cover = i % 4 == 0 ? 0 : i % 4 == 1 ? 128 : 255, left = cover;
            black[(i * 4) + 3] = (byte)cover;
            int[] shares = new int[3];
            for (int s = 0; s < 3; s++)
            {
                shares[s] = random.Next(left + 1);
                left -= shares[s];
            }

            for (int c = 0; c < 3; c++)
            {
                black[(i * 4) + c] = (byte)random.Next(left + 1);
                for (int s = 0; s < 3; s++)
                {
                    white[s][(i * 4) + c] = (byte)(black[(i * 4) + c] + shares[s]);
                }
            }

            for (int s = 0; s < 3; s++)
            {
                white[s][(i * 4) + 3] = (byte)cover;
            }
        }

        var plates = PaintPlates.Of(black, white);
        int[][] colours = { new[] { 200, 30, 90 }, new[] { 10, 250, 120 }, new[] { 77, 130, 255 } };
        for (int i = 0; i < Texels * 4; i += 4)
        {
            for (int c = 0; c < 3; c++)
            {
                double want = black[i + c], got = 0;
                for (int s = 0; s < 3; s++)
                {
                    want += (white[s][i + c] - black[i + c]) * colours[s][c] / 255.0;
                    double a = plates[s + 1][i + 3] / 255.0;
                    got = (got * (1 - a)) + (colours[s][c] * a);
                }

                double plate = plates[0][i + 3] / 255.0;
                got = (got * (1 - plate)) + (plates[0][i + c] * plate);
                Assert.InRange(got, want - 3, want + 3);
            }
        }
    }

    private static PaintBitmap? NoPattern(string pattern, string skin) => null;

    private static PaintBitmap? Pattern(string pattern, string skin) => pattern == "FORTUNE" && skin == Skin ? Noise() : null;

    private static PaintBitmap Noise()
    {
        var random = new Random(7);
        byte[] shading = new byte[Size * Size * 3], zones = new byte[Size * Size];
        random.NextBytes(shading);
        random.NextBytes(zones);
        return new PaintBitmap { Width = Size, Height = Size, Shading = shading, Slot1 = zones, Slot2 = new byte[Size * Size], Slot3 = new byte[Size * Size] };
    }

    // The skin's texels as a picture, whose rows run the other way.
    private static PaintImage Shown(PaintBitmap bm, byte[] rgb) => PaintImage.Picture(bm.Width, bm.Height, Enumerable.Range(0, bm.Height)
        .SelectMany(y => Enumerable.Range(bm.At(0, y), bm.Width)).SelectMany(i => new byte[] { rgb[i * 3], rgb[(i * 3) + 1], rgb[(i * 3) + 2], 255 }).ToArray());

    private static PaintImage Stripes() =>
        PaintImage.Picture(Size, Size, Enumerable.Range(0, Size * Size).SelectMany(i => i % Size / 4 % 2 == 0 ? new byte[] { 240, 190, 20, 255 } : new byte[4]).ToArray());

    private static PaintJob Job()
    {
        var job = new PaintJob { Name = "Stripes", Colors = new[] { new byte[] { 200, 30, 40 }, new byte[] { 20, 40, 150 }, new byte[] { 230, 230, 210 } } };
        var skin = new PaintJobSkin(Size, Size);
        skin.Layers[PaintLayer.Paint] = Stripes();
        job.Planes[Fury] = new PaintJobPlane();
        job.Planes[Fury].Skins[Skin] = skin;
        return job;
    }

    private PaintJobs Opened() => PaintJobs.OpenShipped(Pattern, _shipped.Jobs);

    private void Ship(string id, PaintJob job)
    {
        PaintJobFile.SaveShipped(PaintJobFile.ToShip(job), Path.Combine(_shipped.Jobs, id));
        PaintJobs.Shipped = Opened();
    }
}
