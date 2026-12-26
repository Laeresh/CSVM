using System;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.UI.Hangar;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The hangar's live plane picture off engine: which pylons two counts open, where an edit
/// swings the camera, and the camera's hold-then-resume timing.</summary>
public class HangarPreviewTests
{
    // Half the view's width and height as tangents, and some ends of a plane.
    private const float Across = 0.5f;
    private const float Up = 0.36f;
    private static readonly Vector3[] Plane = { new(-6f, 0f, 1f), new(6f, 0f, 1f), new(0f, 2f, 5f), new(0f, -1f, -4f) };

    private static readonly HangarPreviewPose Plain = new(
        7, 0, 0, 4, new PaintColour(1, 2, 3), new PaintColour(4, 5, 6), new PaintColour(7, 8, 9), 10, 11, 12);

    [Theory]
    [InlineData(0, 0, new int[0])]
    [InlineData(2, 3, new[] { 1, 2, 5, 6, 7 })]
    [InlineData(4, 4, new[] { 1, 2, 3, 4, 5, 6, 7, 8 })]
    [InlineData(9, 1, new[] { 1, 2, 3, 4, 5 })]
    public void OpenPylons_TakesEachWingsFirstCellsInOrder(int left, int right, int[] expected) =>
        Assert.Equal(expected, CustomPlaneBuild.OpenPylons(left, right));

    [Fact]
    public void FocusFor_NamesTheEditedPart()
    {
        Assert.Equal(HangarPreviewFocus.None, HangarPreviewPose.FocusFor(null, Plain));
        // The camera takes the side the pylon hangs on: 1 and 5 are to port, 2 and 6 to starboard.
        Assert.Equal(HangarPreviewFocus.LeftWing, HangarPreviewPose.FocusFor(Plain, Plain with { LeftHardpoints = 1 }));
        Assert.Equal(HangarPreviewFocus.RightWing, HangarPreviewPose.FocusFor(Plain, Plain with { LeftHardpoints = 2 }));
        Assert.Equal(HangarPreviewFocus.LeftWing, HangarPreviewPose.FocusFor(Plain, Plain with { RightHardpoints = 1 }));
        Assert.Equal(HangarPreviewFocus.RightWing, HangarPreviewPose.FocusFor(Plain with { RightHardpoints = 2 }, Plain with { RightHardpoints = 1 }));
        Assert.Equal(HangarPreviewFocus.Nose, HangarPreviewPose.FocusFor(Plain, Plain with { NoseDecal = 3 }));
        Assert.Equal(HangarPreviewFocus.Tail, HangarPreviewPose.FocusFor(Plain, Plain with { TailDecal = 3 }));
        Assert.Equal(HangarPreviewFocus.Wing, HangarPreviewPose.FocusFor(Plain, Plain with { WingDecal = 3 }));
    }

    [Fact]
    public void FocusFor_PaintAndAirframeEditsMoveNothing()
    {
        Assert.Equal(HangarPreviewFocus.None, HangarPreviewPose.FocusFor(Plain, Plain with { Pattern = 1 }));
        Assert.Equal(HangarPreviewFocus.None, HangarPreviewPose.FocusFor(Plain, Plain with { Colour2 = new PaintColour(0, 0, 0) }));
        Assert.Equal(HangarPreviewFocus.None, HangarPreviewPose.FocusFor(Plain, Plain with { Airframe = 2, LeftHardpoints = 4 }));
    }

    [Fact]
    public void SamePaint_IgnoresAirframeAndStores()
    {
        Assert.True(Plain.SamePaint(Plain with { Airframe = 1, LeftHardpoints = 3, RightHardpoints = 2 }));
        Assert.False(Plain.SamePaint(Plain with { WingDecal = 0 }));
        Assert.False(Plain.SamePaint(Plain with { Colour3 = new PaintColour(9, 9, 9) }));
    }

    [Fact]
    public void Camera_TurnsOnItsOwn()
    {
        var camera = new HangarPreviewCamera();
        float before = camera.Yaw;
        camera.Advance(1f);
        Assert.True(camera.Turning);
        Assert.Equal(before + HangarPreviewCamera.TurnRate, camera.Yaw, 3);
    }

    [Fact]
    public void Camera_FocusSwingsHoldsThenResumes()
    {
        var camera = new HangarPreviewCamera();
        camera.Focus(HangarPreviewFocus.LeftWing, portSide: -1f);
        Step(camera, HangarPreviewCamera.FocusHold - 0.1f);
        var aim = HangarPreviewCamera.Aim(HangarPreviewFocus.LeftWing, 0f, -1f)!.Value;
        Assert.False(camera.Turning);
        Assert.Equal(aim.Yaw, camera.Yaw, 2);
        Assert.Equal(aim.Pitch, camera.Pitch, 2);
        Assert.True(aim.Pitch < 0f, "a wing is seen from below");

        Step(camera, 0.2f);
        Assert.True(camera.Turning);
        float held = camera.Yaw;
        camera.Advance(0.05f);
        float early = camera.Yaw - held;
        Assert.InRange(early, 0f, HangarPreviewCamera.TurnRate * 0.05f * 0.5f);
    }

    [Fact]
    public void Camera_WingSidesFollowThePortSign()
    {
        var left = HangarPreviewCamera.Aim(HangarPreviewFocus.LeftWing, 0f, portSide: 1f)!.Value;
        var right = HangarPreviewCamera.Aim(HangarPreviewFocus.RightWing, 0f, portSide: 1f)!.Value;
        Assert.True(left.Yaw > 0f && right.Yaw < 0f);
        Assert.Null(HangarPreviewCamera.Aim(HangarPreviewFocus.None, 0f, 1f));
    }

    [Fact]
    public void Camera_DragHoldsTheTurnUntilIdle()
    {
        var camera = new HangarPreviewCamera();
        camera.Orbit(0.5f, 10f);
        Assert.Equal(HangarPreviewCamera.MaxPitch, camera.Pitch);
        float yaw = camera.Yaw;
        Step(camera, HangarPreviewCamera.DragIdle - 0.1f);
        Assert.Equal(yaw, camera.Yaw);
        Step(camera, 0.2f);
        Assert.True(camera.Turning);
    }

    [Fact]
    public void AStillCameraShowsAllFromEveryAngleAndZoomsAboutAPoint()
    {
        var camera = new HangarPreviewCamera { Still = true };
        for (int i = 0; i < 40; i++)
        {
            camera.Orbit(0.37f, i % 2 == 0 ? 0.4f : -0.5f);
            float farthest = Plane.Max(p => Farthest(Seen(camera, p)));
            Assert.InRange(farthest, 0.9f, 0.951f);
        }

        var on = new Vector3(2f, 0.2f, 0.5f);
        var was = Seen(camera, on);
        camera.ZoomAt(on, 0.7f, Fit(camera), 7f);
        Assert.True(Seen(camera, on).DistanceTo(was) < 1e-3f && camera.Distance(100f) < 100f);
        camera.ZoomAt(on, 10f, Fit(camera), 7f);
        Assert.Equal(Vector3.Zero, camera.Pivot);
    }

    [Theory]
    [InlineData(HangarPreviewSide.Left, -1f, 0f, 0f, 0f, 1f, 0f)]
    [InlineData(HangarPreviewSide.Right, 1f, 0f, 0f, 0f, 1f, 0f)]
    [InlineData(HangarPreviewSide.Front, 0f, 0f, -1f, 0f, 1f, 0f)]
    [InlineData(HangarPreviewSide.Back, 0f, 0f, 1f, 0f, 1f, 0f)]
    [InlineData(HangarPreviewSide.Top, 0f, 1f, 0f, 0f, 0f, -1f)]
    [InlineData(HangarPreviewSide.Bottom, 0f, -1f, 0f, 0f, 0f, -1f)]
    public void AStillCameraStandsStraightInFrontOfASideWithAllOfThePlane(HangarPreviewSide side, float x, float y, float z, float upX, float upY, float upZ)
    {
        var camera = new HangarPreviewCamera { Still = true };
        camera.Orbit(1.9f, -0.8f);
        camera.ZoomAt(new Vector3(3f, 0f, 1f), 0.4f, Fit(camera), 7f);
        camera.Look(side);
        Step(camera, HangarPreviewCamera.SwingSeconds + 0.02f);

        Assert.Equal(side, camera.Side);
        Assert.Equal(HangarPreviewCamera.LongLens, camera.Lens);
        Assert.InRange(camera.Back.DistanceTo(new Vector3(x, y, z)), 0f, 1e-6f);
        Assert.InRange(camera.Axes.Y.DistanceTo(new Vector3(upX, upY, upZ)), 0f, 1e-6f);
        Assert.InRange(camera.Axes.Determinant(), 0.99999f, 1.00001f);
        Assert.Equal(Vector3.Zero, camera.Pivot);
        Assert.InRange(Plane.Max(p => Farthest(Seen(camera, p))), 0.94f, 0.951f);

        // As large wherever it stands: two points on one line to the eye show at one place.
        var away = camera.Back * 3f;
        Assert.InRange(Seen(camera, Plane[0] + away).DistanceTo(Seen(camera, Plane[0] - away)), 0f, 0.03f);

        // The wheel comes nearer and leaves the side as it is.
        var was = Seen(camera, Plane[2]);
        camera.ZoomAt(Plane[2], 0.5f, Fit(camera), 7f);
        Step(camera, 1f);
        Assert.Equal(side, camera.Side);
        Assert.InRange(Seen(camera, Plane[2]).DistanceTo(was), 0f, 1e-3f);
    }

    [Fact]
    public void AWayToASideAndBackToTheNormalLensHasNoJump()
    {
        var camera = new HangarPreviewCamera { Still = true };
        camera.ZoomAt(new Vector3(2f, 0f, 0f), 0.5f, Fit(camera), 7f);
        void Smooth(float seconds, float most)
        {
            for (float t = 0f; t < seconds; t += 0.005f)
            {
                var before = Plane.Select(p => Seen(camera, p)).ToArray();
                camera.Advance(0.005f);
                Assert.InRange(Plane.Select((p, i) => Seen(camera, p).DistanceTo(before[i])).Max(), 0f, most);
            }
        }

        camera.Look(HangarPreviewSide.Top);
        Smooth(0.4f, 0.12f);
        camera.ZoomAt(Vector3.Zero, 0.5f, Fit(camera), 7f);
        float size = Seen(camera, new Vector3(1f, 0f, 0f)).DistanceTo(Seen(camera, new Vector3(-1f, 0f, 0f)));
        camera.Orbit(0.02f, -0.02f);
        Assert.Null(camera.Side);
        Assert.InRange(camera.Pitch, 1.54f, 1.56f);
        Smooth(0.4f, 0.03f);
        Assert.Equal(1f, camera.Lens);
        Assert.InRange(Seen(camera, new Vector3(1f, 0f, 0f)).DistanceTo(Seen(camera, new Vector3(-1f, 0f, 0f))) / size, 0.99f, 1.01f);

        // A drag on the way ends it there.
        camera.Look(HangarPreviewSide.Left);
        Step(camera, 0.1f);
        camera.Orbit(0.1f, 0f);
        float yaw = camera.Yaw;
        Step(camera, 1f);
        Assert.Equal((yaw, 1f, (HangarPreviewSide?)null), (camera.Yaw, camera.Lens, camera.Side));
    }

    // The place of a point as a share of half the view.
    private static Vector2 Seen(HangarPreviewCamera camera, Vector3 at)
    {
        var from = at - camera.Pivot - (camera.Back * camera.Distance(Fit(camera)));
        return new Vector2(from.Dot(camera.Axes.X) / Across, from.Dot(camera.Axes.Y) / Up) / (-from.Dot(camera.Axes.Z) * camera.Lens);
    }

    private static float Farthest(Vector2 at) => MathF.Max(MathF.Abs(at.X), MathF.Abs(at.Y));

    private static float Fit(HangarPreviewCamera camera) => camera.Fit(Plane, Across * camera.Lens, Up * camera.Lens);

    private static void Step(HangarPreviewCamera camera, float seconds)
    {
        for (float t = 0f; t < seconds - 1e-4f; t += 0.01f)
        {
            camera.Advance(MathF.Min(0.01f, seconds - t));
        }
    }
}
