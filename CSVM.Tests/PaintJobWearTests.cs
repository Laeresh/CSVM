using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Session.Career;
using CSVM.Session.Roster;
using CSVM.UI.Menu;
using Xunit;

namespace CSVM.Tests;

/// <summary>A paint job on a saved plane, over made-up jobs: the planes offered it, what they wear, and what a
/// missing one leaves. Also the save, the airframe change and the gang's paint.</summary>
[Collection("PaintJobs.Current")]
public sealed class PaintJobWearTests : IDisposable
{
    // The Fury and the Devastator, the two airframes the job "both" covers; "fury" covers the first alone.
    private const int Fury = 7;
    private const int Devastator = HangarFeature.DefaultAirframe;
    private const int Uncovered = 3;
    private const string Skin = "tst_wing";
    private const string Surface = "left-wing-top";
    private const int Size = 8;

    private readonly PaintJobs _before = PaintJobs.Current;
    private readonly string _dir = TestData.TempDir();

    public PaintJobWearTests()
    {
        PaintJobFile.Save(Job("Two Planes", Fury, Devastator), Path.Combine(_dir, "both"));
        PaintJobFile.Save(Job("One Plane", Fury), Path.Combine(_dir, "FORTUNE.zip"));
        PaintJobs.Current = Opened();
    }

    private static string FuryNode => StockAirframes.Node(Fury);

    public void Dispose()
    {
        // Wearing a job reads its files on another thread, which would keep the folder from going.
        foreach (string job in PaintJobs.Current.Jobs.Keys)
        {
            PaintJobs.Current.Prepare(job, FuryNode).ContinueWith(_ => { }).Wait();
        }

        PaintJobs.Current = _before;
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void AJobIsOfferedAfterThePatterns_OnThePlanesItCoversAlone()
    {
        string?[] Offered(int airframe) => HangarPaint.PaintPicks(new CustomPlaneDef { Airframe = airframe }, PaintJobs.Current).Select(p => p.Job).ToArray();

        // A job named after a pattern is a row of its own.
        Assert.Equal(new[] { "both", "FORTUNE" }, Offered(Fury)[^2..]);
        Assert.Equal("both", Offered(Devastator)[^1]);
        Assert.All(Offered(Uncovered), Assert.Null);
        Assert.All(Offered(Fury)[..^2], Assert.Null);
        Assert.Equal("Two Planes", HangarPaint.PaintLabel(UiStrings.Empty, new PaintChoice(CustomPlaneDef.StockPattern, "both")));
    }

    [Fact]
    public void AWornJobPaintsItsSkins_AndTwoJobsNeverShareAPainter()
    {
        var def = Worn("both");
        var scheme = CustomPlaneBuild.PaintOn(def, FuryNode);

        Assert.Equal("both", scheme.PaintJob);
        Assert.NotNull(scheme.SurfacePaint!(Skin, null));
        Assert.NotNull(scheme.SurfacePaint(Skin, Surface));
        Assert.Null(scheme.SurfacePaint(Skin, "left-wing-bottom"));
        Assert.Null(scheme.SurfacePaint("another_skin", null));

        // The same bitmap comes back for the next plane.
        Assert.Same(scheme.SurfacePaint(Skin, null), CustomPlaneBuild.PaintOn(def, FuryNode).SurfacePaint!(Skin, null));

        def.PaintJob = "FORTUNE";
        var other = CustomPlaneBuild.PaintOn(def, FuryNode);
        def.PaintJob = null;
        var plain = CustomPlaneBuild.PaintOn(def, FuryNode);
        Assert.Equal(3, new[] { scheme, other, plain }.Select(s => AiAirframePool.KeyFor(FuryNode, s)).Distinct().Count());
        Assert.Equal(scheme.ToString(), scheme.Copy().ToString());
    }

    [Fact]
    public void TheSkinsLongestUnusedAreDroppedPastTheBound()
    {
        var jobs = PaintJobs.Current;
        jobs.Prepare("both", FuryNode).Wait();
        long one = jobs.Held;
        Assert.True(one > 0);

        // Room for one plane's skins: the second plane's push the first's out.
        jobs.Keep = one;
        jobs.Prepare("both", StockAirframes.Node(Devastator)).Wait();
        Assert.Equal(one, jobs.Held);

        // A dropped skin is made again.
        Assert.NotNull(CustomPlaneBuild.PaintOn(Worn("both"), FuryNode).SurfacePaint!(Skin, null));
        Assert.InRange(jobs.Held, 1, one);
    }

    [Fact]
    public void AMissingJobFliesFortuneInTheSameColours_AndTheSaveStillNamesIt()
    {
        var store = new CustomPlaneStore(Path.Combine(_dir, "planes"));
        var def = Worn("both");
        HangarPaint.SetColour(def, 0, 3);
        store.Save(def);
        Directory.Delete(Path.Combine(_dir, "both"), recursive: true);
        PaintJobs.Current = Opened();

        var loaded = store.Load(def.Name)!;
        var scheme = CustomPlaneBuild.PaintOn(loaded, FuryNode);

        Assert.Equal("both", loaded.PaintJob);
        Assert.Null(scheme.PaintJob);
        Assert.Null(scheme.SurfacePaint);
        Assert.Equal(CustomPlaneBuild.PatternName(CustomPlaneDef.StockPattern), scheme.Pattern);
        Assert.Equal(def.PaintColours, loaded.PaintColours);

        // The list stands on what the plane wears, and picking that row again keeps the name.
        Assert.Equal(new PaintChoice(CustomPlaneDef.StockPattern), HangarPaint.PaintOf(loaded));
        Assert.False(HangarPaint.SetPattern(loaded, CustomPlaneDef.StockPattern));
        Assert.Equal("both", loaded.PaintJob);
        Assert.True(HangarPaint.SetPattern(loaded, HangarPaint.WearablePatterns(Fury).First(p => p != CustomPlaneDef.StockPattern)));
        Assert.Null(loaded.PaintJob);
    }

    [Theory]
    [InlineData("../../both")]
    [InlineData("C:\\Windows")]
    [InlineData("FORTUNE ")]
    public void AnIdIsOnlyEverLookedUp(string id)
    {
        var def = Worn("both");
        def.PaintJob = id;
        var loaded = CustomPlaneStore.Deserialize(CustomPlaneStore.Serialize(def))!;

        Assert.Equal(id, loaded.PaintJob);
        Assert.Null(CustomPlaneBuild.PaintOn(loaded, FuryNode).PaintJob);
    }

    [Fact]
    public void AnIdNoFolderCouldHaveIsDropped_AndABuildWithoutOneSavesAsBefore()
    {
        var def = Worn("both");
        foreach (string id in new[] { string.Empty, new string('a', CustomPlaneDef.MaxPaintJobLength + 1), "a\nb" })
        {
            def.PaintJob = id;
            Assert.Null(CustomPlaneStore.Deserialize(CustomPlaneStore.Serialize(def))!.PaintJob);
        }

        def.PaintJob = null;
        Assert.DoesNotContain("\"job\"", CustomPlaneStore.Serialize(def));
        Assert.Null(CustomPlaneStore.Deserialize(CustomPlaneStore.Serialize(def).Replace("\"pattern\"", "\"job\": 5, \"pattern\""))!.PaintJob);
    }

    [Fact]
    public void AnAirframeTheJobLacksDropsIt_AndOneItCoversKeepsIt()
    {
        var feature = new HangarFeature(UiStrings.Empty, StockAirframes.Node);
        feature.Open(new CustomPlaneStore(Path.Combine(_dir, "planes")));
        feature.StartDefaultPlane(Fury);
        Assert.True(HangarPaint.SetPaint(feature.Scratch, new PaintChoice(CustomPlaneDef.StockPattern, "both")));
        int[] colours = feature.Scratch.PaintColours.ToArray();

        Pick(feature, Devastator);
        Assert.Equal("both", feature.Scratch.PaintJob);

        Pick(feature, Uncovered);
        Assert.Null(feature.Scratch.PaintJob);
        Assert.Equal(colours, feature.Scratch.PaintColours);
    }

    [Fact]
    public void TheGangTakesTheJobWhereItCoversThePlane_AndTheColoursElsewhere()
    {
        CustomPlaneDef Plane(string name, int airframe) => new() { Name = name, Airframe = airframe, Engine = 1 };
        var state = CareerState.New("Paint Gang", 5, new[] { Plane("A", Fury), Plane("B", Devastator), Plane("C", Uncovered) }, new CareerTunes());
        var builds = state.Planes.Select(p => p.Build).ToList();
        builds[2].PaintPattern = HangarPaint.WearablePatterns(Uncovered).First(p => p != CustomPlaneDef.StockPattern);
        int kept = builds[2].PaintPattern;
        Assert.True(HangarPaint.SetPaint(builds[0], new PaintChoice(CustomPlaneDef.StockPattern, "both")));

        Assert.True(state.Workshop.PaintGang(0));

        Assert.Equal(("both", CustomPlaneDef.StockPattern), (builds[1].PaintJob, builds[1].PaintPattern));
        Assert.Equal((null, kept), (builds[2].PaintJob, builds[2].PaintPattern));
        Assert.Equal(builds[0].PaintColours, builds[2].PaintColours);
        Assert.Equal("both", CareerStore.Deserialize(CareerStore.Serialize(state))!.Planes[1].Build.PaintJob);

        // A guest reads the same save and shows no job: its own "both" may be another paint.
        var guest = new CareerFeature(() => new CareerStore(Path.Combine(_dir, "guest")));
        Assert.True(guest.Follow(CareerStore.Serialize(state)));
        Assert.All(guest.Current!.Planes, p => Assert.Null(p.Build.PaintJob));
        Assert.Equal(CustomPlaneDef.StockPattern, guest.Current.Planes[0].Build.PaintPattern);

        // A pattern painted over the gang takes the job off again.
        Assert.True(HangarPaint.SetPattern(builds[0], CustomPlaneDef.StockPattern));
        Assert.True(state.Workshop.PaintGang(0));
        Assert.Null(builds[1].PaintJob);
    }

    private static void Pick(HangarFeature feature, int airframe)
    {
        feature.PickAirframe(airframe);
        if (feature.DefaultsAsk != null)
        {
            feature.AnswerDefaultsAsk(false);
        }
    }

    private static CustomPlaneDef Worn(string id)
    {
        var def = new CustomPlaneDef { Name = "Wearer", Airframe = Fury, Engine = 1 };
        Assert.True(HangarPaint.SetPaint(def, new PaintChoice(CustomPlaneDef.StockPattern, id)));
        return def;
    }

    private static PaintJob Job(string name, params int[] airframes)
    {
        var job = new PaintJob { Name = name, Scale = 1 };
        foreach (int airframe in airframes)
        {
            var skin = new PaintJobSkin(Size, Size);
            skin.Layers[PaintLayer.Paint] = Painted();
            skin.Surfaces[Surface] = new SortedDictionary<PaintLayer, PaintImage> { [PaintLayer.Paint] = Painted() };
            job.Planes[StockAirframes.Node(airframe)] = new PaintJobPlane();
            job.Planes[StockAirframes.Node(airframe)].Skins[Skin] = skin;
        }

        return job;
    }

    private static PaintImage Painted() => PaintImage.Picture(Size, Size, Enumerable.Repeat((byte)200, Size * Size * 4).ToArray());

    private PaintJobs Opened() => PaintJobs.Open(_dir, (pattern, skin) => pattern != "FORTUNE" || skin != Skin ? null : new PaintBitmap
    {
        Width = Size,
        Height = Size,
        Shading = new byte[Size * Size * 3],
        Slot1 = new byte[Size * Size],
        Slot2 = new byte[Size * Size],
        Slot3 = new byte[Size * Size],
    });
}
