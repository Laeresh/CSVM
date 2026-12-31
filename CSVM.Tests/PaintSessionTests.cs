using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using Xunit;

namespace CSVM.Tests;

/// <summary>The painter's files over synthetic folders: what a job's name becomes on disk and what Remove may touch.
/// Unsaved work survives a killed run and a save that fails.</summary>
[Trait("Tier", "Quick")]
public class PaintSessionTests
{
    private const string Plane = "player_test";
    private const string Other = "player_other";
    private const string Wing = "tst_wing";

    private static readonly PaintBitmap Grey = new()
    {
        Width = 16,
        Height = 16,
        Shading = Enumerable.Repeat((byte)128, 768).ToArray(),
        Slot1 = new byte[256],
        Slot2 = new byte[256],
        Slot3 = new byte[256],
    };

    private readonly string _root = TestData.TempDir();

    private string Folder => Path.Combine(_root, "Mods", "Paint");

    [Theory]
    [InlineData("Red Baron", "Red Baron")]
    [InlineData("Grün 日本", "Grün 日本")]
    [InlineData("../../evil", "evil")]
    [InlineData("C:\\Windows", "C--Windows")]
    [InlineData("job.zip", "job-zip")]
    [InlineData("name. ", "name")]
    [InlineData("...", "paint")]
    [InlineData("con", "con-paint")]
    [InlineData("LPT1", "LPT1-paint")]
    [InlineData("nul.txt", "nul-txt")]
    public void AJobsNameBecomesASafeFolderName(string name, string id) => Assert.Equal(id, PaintJobStore.SafeName(name));

    /// <summary>A job saved while a tiled surface was one keeps its paint on each piece, worn and in the editor.</summary>
    [Fact]
    public void ACopyOfASurfaceNowInPiecesGoesToEachOfThem()
    {
        var job = Job("Old");
        var skin = job.Planes[Plane].Skins[Wing] = new PaintJobSkin(16, 16);
        byte[] red = Enumerable.Repeat(new byte[] { 200, 0, 0, 255 }, 256).SelectMany(p => p).ToArray();
        skin.Surfaces["left-wing"] = new() { [PaintLayer.Paint] = PaintImage.Picture(16, 16, red) };
        skin.Surfaces["left-wing_2"] = new() { [PaintLayer.Paint] = PaintImage.Picture(16, 16, red.Select(b => (byte)(b / 2)).ToArray()) };
        Assert.NotNull(PaintJobSkins.Skin(job, Plane, Wing, "left-wing_1", Patterns));
        Assert.Null(PaintJobSkins.Skin(job, Plane, Wing, "right-wing_1", Patterns));

        var session = new PaintSession(new PaintJobStore(Folder), new PaintRecovery(_root), "old", job, Patterns,
            _ => new[] { new PaintSkinSize(Wing, 16, 16, new[] { "left-wing_1", "left-wing_2", "left-wing_3", "right-wing_1" }) });
        session.Open(Plane);
        int Red(string surface) => session.Document!.Pick(new PaintTarget(Wing, surface), 3, 3)!.Value.Paint.R;
        Assert.Equal((200, 100, 200, 0), (Red("left-wing_1"), Red("left-wing_2"), Red("left-wing_3"), Red("right-wing_1")));
        Assert.Equal(new[] { "left-wing_1", "left-wing_2", "left-wing_3" }, session.Document!.ToPlane().Skins[Wing].Surfaces.Keys);
    }

    [Fact]
    public void ALongNameIsCutWithoutSplittingACharacter()
    {
        string id = PaintJobStore.SafeName(string.Concat(Enumerable.Repeat("𠮷", 64)));
        Assert.Equal(string.Concat(Enumerable.Repeat("𠮷", 20)), id);
    }

    [Fact]
    public void ATakenNameGetsANumberWhateverHoldsIt()
    {
        var store = new PaintJobStore(Folder);
        Assert.Equal("Shark", store.Add(Job("Shark")));
        Assert.Equal("SHARK-2", store.Add(Job("SHARK")));
        PaintJobFile.Save(Job("Zipped"), Path.Combine(Folder, "zipped.zip"));
        Assert.Equal("Zipped-2", store.Add(Job("Zipped")));
        Directory.CreateDirectory(Path.Combine(Folder, "Notes"));
        Assert.Equal("Notes-2", store.Add(Job("Notes")));
        Assert.Equal(
            new[] { "Shark", "SHARK-2", "Zipped-2", "Notes-2", "zipped" }.Order(StringComparer.OrdinalIgnoreCase),
            PaintJobs.Open(Folder).Jobs.Keys);
    }

    [Fact]
    public void RemoveTakesThePaintJobAlone()
    {
        var store = new PaintJobStore(Folder);
        string id = store.Add(Painted("Shark"));
        string kept = store.Add(Painted("Other"));
        string outside = Path.Combine(_root, "Mods", "Decals");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "mine.txt"), "x");
        string foreign = Path.Combine(Folder, "Photos");
        Directory.CreateDirectory(foreign);
        File.WriteAllText(Path.Combine(foreign, "holiday.png"), "x");

        foreach (string bad in new[] { "Photos", "..", ".", string.Empty, "../Decals", outside, "nowhere", "Shark/images" })
        {
            Assert.Throws<InvalidDataException>(() => store.Remove(bad));
        }

        store.Remove(id.ToUpperInvariant());
        Assert.False(Directory.Exists(Path.Combine(Folder, id)));
        Assert.True(File.Exists(Path.Combine(foreign, "holiday.png")));
        Assert.True(File.Exists(Path.Combine(outside, "mine.txt")));
        Assert.Equal(new[] { kept }, PaintJobs.Open(Folder).Jobs.Keys);
    }

    [Fact]
    public void RemoveLeavesThePlayersOwnFilesInAJobsFolder()
    {
        var store = new PaintJobStore(Folder);
        string at = Path.Combine(Folder, store.Add(Painted("Shark")));
        File.WriteAllText(Path.Combine(at, "images", "sketch.png"), "x");
        File.WriteAllText(Path.Combine(at, "shark.kra"), "x");
        store.Remove("Shark");
        Assert.Equal(
            new[] { "shark.kra", "sketch.png" },
            Directory.GetFiles(at, "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f)).Order());
    }

    [Fact]
    public void RemoveTakesAFolderAndItsZipNamesakeOneAtATime()
    {
        var store = new PaintJobStore(Folder);
        store.Add(Job("Twin"));
        PaintJobFile.Save(Job("Twin"), Path.Combine(Folder, "Twin.zip"));
        store.Remove("Twin");
        Assert.True(File.Exists(Path.Combine(Folder, "Twin.zip")));
        store.Remove("Twin");
        Assert.Empty(Directory.EnumerateFileSystemEntries(Folder));
    }

    [Fact]
    public void ALinkedJobIsNeitherWrittenNorRemoved()
    {
        string elsewhere = Path.Combine(_root, "elsewhere");
        PaintJobFile.Save(Painted("Linked"), elsewhere);
        Directory.CreateDirectory(Folder);
        string link = Path.Combine(Folder, "Linked");
        Link(link, elsewhere);
        try
        {
            Assert.NotNull(new DirectoryInfo(link).LinkTarget);
            var store = new PaintJobStore(Folder);
            Assert.Contains("is a link", Assert.Throws<InvalidDataException>(() => store.Remove("Linked")).Message);
            Assert.Contains("is a link", Assert.Throws<InvalidDataException>(() => store.Save("Linked", Job("Linked"))).Message);
            Assert.Single(PaintJobFile.Load(elsewhere).Planes[Plane].Skins);
        }
        finally
        {
            // ⚠ Never recursive: this takes the link and leaves what it points at.
            Directory.Delete(link);
        }

        Assert.True(File.Exists(Path.Combine(elsewhere, PaintJobFile.DefinitionFile)));
    }

    [Fact]
    public void ARenameKeepsTheIdAndADuplicateGetsItsOwn()
    {
        var store = new PaintJobStore(Folder);
        string id = store.Add(Painted("Shark"));
        store.Rename(id, "Tiger");
        string copy = store.Duplicate(id, "Tiger 2");
        var jobs = PaintJobs.Open(Folder).Jobs;
        Assert.Equal(("Shark", "Tiger"), (id, jobs[id].Name));
        Assert.Equal(("Tiger 2", "Tiger 2"), (copy, jobs[copy].Name));
        Assert.Equal(PaintJobFile.HashOf(jobs[id], Plane), PaintJobFile.HashOf(jobs[copy], Plane));
    }

    [Fact]
    public void ASaveNeverLandsOnAFolderThatIsNoPaintJob()
    {
        var store = new PaintJobStore(Folder);
        string at = Path.Combine(Folder, "Shark");
        Directory.CreateDirectory(at);
        File.WriteAllText(Path.Combine(at, "job.json"), "my own notes");
        Assert.Equal("Shark-2", store.Save("Shark", Job("Shark")));
        Assert.Equal("my own notes", File.ReadAllText(Path.Combine(at, "job.json")));
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void ARecoveryCopyWaitsForARestAndGoesWithTheSave()
    {
        var session = Started(out var store, out var recovery);
        Stroke(session);
        session.Step(PaintSession.RestSeconds - 0.1);
        Stroke(session);
        session.Step(PaintSession.RestSeconds - 0.1);
        Assert.Empty(recovery.Ids);
        Rest(session, recovery);
        Assert.Equal(new[] { "Shark" }, recovery.Ids);
        Assert.Empty(store.Load("Shark").Planes[Plane].Skins);

        // The run is killed here: another one finds the copy with the stroke in it.
        var again = new PaintSession(store, recovery, "Shark", recovery.Load("Shark"), Patterns, Skins, unsaved: true);
        again.Open(Plane);
        Assert.Single(again.Job.Planes[Plane].Skins);
        again.Save();
        Assert.False(again.Unsaved);
        Assert.Empty(recovery.Ids);

        // Its pictures came out of the copy, which is gone, and still save again.
        Stroke(again, 40);
        again.Save();
        Assert.Single(store.Load("Shark").Planes[Plane].Skins);
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void AFailedSaveKeepsTheWorkAndItsRecoveryCopy()
    {
        var session = Started(out var store, out var recovery);
        Stroke(session);
        Rest(session, recovery);
        using (File.Open(Path.Combine(Folder, "Shark", "job.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(session.Save);
        }

        Assert.True(session.Unsaved);
        Assert.Equal(new[] { "Shark" }, recovery.Ids);
        session.Save();
        Assert.Single(store.Load("Shark").Planes[Plane].Skins);
        Assert.Single(Directory.GetDirectories(Folder));
    }

    [Fact]
    public void AnotherPlaneKeepsTheFirstOnesPaint()
    {
        var session = Started(out var store, out _);
        Stroke(session);
        session.AddPlanes(new[] { Other }, "FORTUNE", blank: true);
        Assert.Equal(Other, session.Plane);

        // A saved skin the base pattern lacks does not open, and the plane before it stays.
        var broken = new PaintJobPlane();
        broken.Skins["tst_gone"] = new PaintJobSkin(16, 16);
        session.Job.Planes["player_broken"] = broken;
        Assert.Throws<InvalidDataException>(() => session.Open("player_broken"));
        Assert.Equal(Other, session.Plane);
        session.Job.Planes.Remove("player_broken");

        session.Save();
        var saved = store.Load("Shark");
        Assert.Single(saved.Planes[Plane].Skins);
        Assert.True(saved.Planes[Other].Blank);
    }

    [Fact]
    public void PlanesAddedTogetherAreAllCoveredAndTheFirstOpens()
    {
        var session = Started(out var store, out _);
        session.AddPlanes(new[] { Other, "player_third" }, "FORTUNE", blank: false);
        Assert.Equal(Other, session.Plane);
        Assert.Throws<ArgumentException>(() => session.AddPlanes(new[] { "player_fourth", Other }, "FORTUNE", blank: false));
        session.Save();
        Assert.Equal(new[] { Other, Plane, "player_third" }, store.Load("Shark").Planes.Keys.Order());
    }

    [Fact]
    public void ADecalPickLeavesTheSnapshotBeforeItAlone()
    {
        var session = Started(out var store, out _);
        session.SetDecal(1, 13);
        var before = session.Snapshot();
        session.SetDecal(2, 4);
        Assert.Equal(new[] { -1, 13, -1 }, before.Decals);
        Assert.True(session.Unsaved);
        session.Save();
        Assert.Equal(new[] { -1, 13, 4 }, store.Load("Shark").Decals);
    }

    [Fact]
    public void AHangarPlaneKeepsItsDecalWhereTheJobHasNone()
    {
        var plane = new CustomPlaneDef { NoseDecal = 30, TailDecal = 8, WingDecal = 7 };
        var job = Job("Bare");
        job.Decals = new[] { -1, 13, -1 };
        plane.WearJob("bare", job);
        Assert.Equal((30, 13, 7), (plane.NoseDecal, plane.TailDecal, plane.WingDecal));
    }

    /// <summary>A skin painted finer keeps its paint at the new grid and saves its own scale, also before its first stroke.</summary>
    [Fact]
    public void ASkinPaintedFinerKeepsItsPaintAndSavesItsScale()
    {
        var session = Started(out var store, out _);
        Assert.Throws<ArgumentException>(() => session.Rescale("tst_glass", 8));
        var shared = session.Snapshot().Planes[Plane];
        session.Rescale(Wing, 2);
        Assert.Empty(shared.Skins);
        Assert.True(session.Unsaved);
        session.Save();
        Assert.Equal(2, store.Load("Shark").Planes[Plane].Skins[Wing].Scale);

        Stroke(session, x: 10);
        var red = session.Document!.Pick(new PaintTarget(Wing), 10, 20)!.Value.Paint;
        session.Rescale(Wing, 8);

        Assert.Equal((8, 128), (session.Document!.ScaleOf(Wing), session.Document.Finished(new PaintTarget(Wing)).Width));
        Assert.Equal(red, session.Document.Pick(new PaintTarget(Wing), 40, 80)!.Value.Paint);
        session.Save();
        Assert.Equal(8, store.Load("Shark").Planes[Plane].Skins[Wing].Scale);
    }

    // A junction on Windows, where a symbolic link needs rights that a test run lacks.
    internal static void Link(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        using var made = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        made.StandardOutput.ReadToEnd();
        made.WaitForExit();
        Assert.Equal(0, made.ExitCode);
    }

    private static PaintJob Job(string name)
    {
        var job = new PaintJob { Name = name };
        job.Planes[Plane] = new PaintJobPlane();
        return job;
    }

    private static PaintJob Painted(string name)
    {
        var job = Job(name);
        var skin = job.Planes[Plane].Skins[Wing] = new PaintJobSkin(16, 16);
        skin.Layers[PaintLayer.Paint] = PaintImage.Picture(64, 64, Enumerable.Repeat((byte)200, 64 * 64 * 4).ToArray());
        return job;
    }

    private static PaintBitmap? Patterns(string pattern, string skin) => skin == Wing ? Grey : null;

    private static IReadOnlyList<PaintSkinSize> Skins(string plane) => new[] { new PaintSkinSize(Wing, 16, 16), new PaintSkinSize("tst_glass", 16, 16) };

    private static void Stroke(PaintSession session, double x = 20)
    {
        var document = session.Document!;
        document.Begin(new PaintBrush(PaintLayer.Paint, 255));
        Assert.NotEmpty(document.Dab(new PaintTarget(Wing), x, 20));
        document.End();
        session.Changed();
    }

    private static void Rest(PaintSession session, PaintRecovery recovery)
    {
        Assert.Null(session.Step(PaintSession.RestSeconds));
        Assert.True(System.Threading.SpinWait.SpinUntil(() => !recovery.Writing, 10000));
        Assert.Null(session.Step(0));
    }

    private PaintSession Started(out PaintJobStore store, out PaintRecovery recovery)
    {
        store = new PaintJobStore(Folder);
        recovery = new PaintRecovery(Path.Combine(_root, "recovery"));
        string id = store.Add(Job("Shark"));
        var session = new PaintSession(store, recovery, id, store.Load(id), Patterns, Skins);
        session.Open(Plane);
        Assert.False(session.Unsaved);
        return session;
    }
}
