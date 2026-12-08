using System.Globalization;
using System.IO;
using System.Threading;
using CSVM.Tooling;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The screenshot folder choice, the pure half of <see cref="CaptureDirector.ShotDir"/>,
/// and the F11 line format, the pure half of <see cref="CaptureDirector.PrintPlacement"/>.</summary>
public class CaptureDirectorTests
{
    private const float BaseFov = 46.8f;
    private const string CameraAt = "--pos=\"100.5,20,-30.25\" --direction=\"0.6,-0.8,0\"";
    private const string PlaneAt = "--pos=\"1,2,3\" --direction=\"-0.6,-0.48,-0.64\"";
    private static readonly Vector3 Eye = new(100.5f, 20f, -30.25f);
    private static readonly Vector3 Forward = new(3f, -4f, 0f);   // unnormalized on purpose
    private static readonly Transform3D Plane = new(
        new Basis(new Vector3(0.8f, 0f, -0.6f), new Vector3(-0.36f, 0.8f, -0.48f), new Vector3(0.6f, 0.48f, 0.64f)),
        new Vector3(1f, 2f, 3f));

    // Built from the host's own root: a drive-letter path is relative off Windows, so
    // GetFullPath would resolve it against the working directory.
    private static readonly string Root = Path.GetPathRoot(Path.GetTempPath())!;

    [Fact]
    public void APosesFileReadsTheScreenshotIndexAsItStands()
    {
        string csv = CaptureDirector.IndexHeader + "\n"
            + "s1,crimsonskies_a.png,\"generated:appalachia,1\",100.5,20,-30.25,0.6,-0.8,0\n"
            + "s1,menu.png,menu,,,,,,\n";
        var poses = CaptureDirector.ParsePoses(csv);
        Assert.Single(poses);
        Assert.Equal("crimsonskies_a", poses[0].Name);
        Assert.Equal(Eye, poses[0].Eye);
        Assert.Equal(new Vector3(0.6f, -0.8f, 0f), poses[0].Direction);
        Assert.Null(poses[0].Fov);
    }

    [Fact]
    public void APosesFileTakesANameALookAtPointAndAFov()
    {
        string csv = "# three columns of eye, then the point it looks at\r\n"
            + "name,x,y,z,lx,ly,lz,fov\r\n"
            + "ridge,1,2,3,1,2,13,30\r\n"
            + "no aim,1,2,3,,,,\r\n"
            + ",4,5,6,4,5,7,\r\n";
        var poses = CaptureDirector.ParsePoses(csv);
        Assert.Equal(2, poses.Count);
        Assert.Equal(new CaptureDirector.ShotPose("ridge", new Vector3(1f, 2f, 3f), new Vector3(0f, 0f, 10f), 30f), poses[0]);
        Assert.Equal("pose_01", poses[1].Name);
        Assert.Null(poses[1].Fov);
    }

    [Fact]
    public void APosesRowTakesItsOwnFramesAndAGlide()
    {
        string csv = "name,x,y,z,dx,dy,dz,frames,glide\n"
            + "a,0,0,0,0,0,1,600,\n"
            + "b,10,0,0,0,0,1,300,1\n"
            + "c,20,0,0,0,0,1,0,no\n";
        var poses = CaptureDirector.ParsePoses(csv);
        Assert.Equal(3, poses.Count);
        Assert.Equal(600, poses[0].Frames);
        Assert.False(poses[0].Glide);
        Assert.Equal(300, poses[1].Frames);
        Assert.True(poses[1].Glide);
        Assert.Null(poses[2].Frames);
        Assert.False(poses[2].Glide);
    }

    [Fact]
    public void ARepoRunWritesToTheRepoRootsScreenshotsFolder()
    {
        var repo = Path.Combine(Root, "CSVM");
        Assert.Equal(Path.Combine(repo, "Screenshots"),
            CaptureDirector.ShotDirFor(Path.Combine(repo, "CSVM") + Path.DirectorySeparatorChar,
                Path.Combine(repo, "tools", "godot"), exported: false));
    }

    [Fact]
    public void AnExportedBuildWritesBesideItsExecutableNotInTheFolderAboveIt()
    {
        // res:// resolves to the exe's folder in an export, so the repo rule would climb out of it.
        var build = Path.Combine(Root, "Games", "CSVM");
        Assert.Equal(Path.Combine(build, "Screenshots"),
            CaptureDirector.ShotDirFor(build + Path.DirectorySeparatorChar, build, exported: true));
    }

    /// <summary>The chase camera sits behind the aircraft, so the frame reproduces only from the
    /// camera's own pose; the aircraft's placement follows it for --fly.</summary>
    [Fact]
    public void AFlightPanePrintsItsCameraThenItsAircraft()
    {
        var lines = CaptureDirector.PlacementLines("--freecam", "--chapter=C3",
            new[] { new CaptureDirector.PanePose(Eye, Forward, BaseFov, Plane) }, BaseFov);

        Assert.Equal(new[]
        {
            $"placement camera: --freecam --chapter=C3 {CameraAt}",
            $"placement aircraft: --fly --chapter=C3 {PlaneAt}",
        }, lines);
    }

    /// <summary>The free camera draws at the external base, so a cockpit angle travels with the
    /// line. Without it the replay frames wider or narrower than the screen did.</summary>
    [Fact]
    public void ACockpitAngleIsCarriedAsFov()
    {
        var lines = CaptureDirector.PlacementLines("--freecam", "--chapter=C1",
            new[] { new CaptureDirector.PanePose(Eye, Forward, 55.125f, null) }, BaseFov);

        Assert.Equal(new[] { $"placement camera: --freecam --chapter=C1 {CameraAt} --fov=55.125" }, lines);
    }

    [Fact]
    public void SplitscreenLabelsEveryPaneRatherThanTakingPlayerOnes()
    {
        var lines = CaptureDirector.PlacementLines("--freecam", "--chapter=C2", new[]
        {
            new CaptureDirector.PanePose(Eye, Forward, BaseFov, Plane),
            new CaptureDirector.PanePose(Eye, Forward, BaseFov, null),
        }, BaseFov);

        Assert.Equal(new[]
        {
            $"placement P1 camera: --freecam --chapter=C2 {CameraAt}",
            $"placement P1 aircraft: --fly --chapter=C2 {PlaneAt}",
            $"placement P2 camera: --freecam --chapter=C2 {CameraAt}",
        }, lines);
    }

    [Fact]
    public void TheIndexGetsOneHeaderThenARowPerShot()
    {
        var dir = Path.Combine(Path.GetTempPath(), "csvm-shot-index-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            CaptureDirector.AppendIndex(dir, CaptureDirector.IndexRow("s1", "a.png", "C3", Eye, new Vector3(0.6f, -0.8f, 0f)));
            CaptureDirector.AppendIndex(dir, CaptureDirector.IndexRow("s1", "b.png", "menu", null, null));
            CaptureDirector.AppendIndex(dir, CaptureDirector.IndexRow("s1", "c.png", "generated:appalachia,42", null, null));
            Assert.Equal(new[]
            {
                CaptureDirector.IndexHeader,
                "s1,a.png,C3,100.5,20,-30.25,0.6,-0.8,0",
                "s1,b.png,menu,,,,,,",
                "s1,c.png,\"generated:appalachia,42\",,,,,,",
            }, File.ReadAllLines(Path.Combine(dir, CaptureDirector.IndexFile)));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void TheLineStaysInvariantUnderAGermanCulture()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            var lines = CaptureDirector.PlacementLines("--anim-lab", "--stage=empty",
                new[] { new CaptureDirector.PanePose(Eye, Forward, 55.125f, null) }, BaseFov);
            Assert.Equal(new[] { $"placement camera: --anim-lab --stage=empty {CameraAt} --fov=55.125" }, lines);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }
}
