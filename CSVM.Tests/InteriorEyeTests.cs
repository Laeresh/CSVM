using System;
using System.IO;
using CSVM.Extraction;
using CSVM.Mech3;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// Where the eye sits in a <c>cockpit1</c> interior (<see cref="PlaneBuilder.InteriorEye"/>). Read
/// in interior units, the <c>cockpit_camera</c> marker puts every airframe's sight glass dead ahead.
/// From the interior's origin the glass sits 2.9 to 15.7 degrees off, the Kestrel's 8.7 sideways.
/// <see cref="PlaneBuilder.InteriorMount"/> keeps that eye on the camera in both views.
/// </summary>
public class InteriorEyeTests
{
    private static readonly Lazy<GameZ> Planes = new(() =>
        GameZ.Load(SessionPaths.PreferUnzipped(Path.Combine(TestData.ExtractedRoot!, "planes.zip"))));

    public static TheoryData<string> Airframes => new()
    {
        "player_bhawk", "player_pfighter", "player_fury", "player_warhawk", "player_autogyro", "player_avenger",
        "player_balmoral", "player_brigand", "player_fbrand", "player_kestrel", "player_peacemaker",
    };

    [ExtractedDataTheory]
    [MemberData(nameof(Airframes))]
    public void FromTheMarkerReadInInteriorUnitsTheSightGlassIsDeadAhead(string plane)
    {
        var gamez = Planes.Value;
        var ray = GlassCentre(gamez, plane) - MarkerRig.FindNamedMarker(gamez, plane, "cockpit_camera");
        AssertAhead(plane, ray);
    }

    // The reading above holds on screen only if the mount adds no rotation and puts the marker's
    // numbers on the camera. A tilted mount, or one with cockpit1's origin on the eye, fails here.
    [ExtractedDataTheory]
    [MemberData(nameof(Airframes))]
    public void TheMountIsAnUntiltedScaleThatPutsTheMarkersNumbersOnTheCamera(string plane)
    {
        var marker = MarkerRig.FindNamedMarker(Planes.Value, plane, "cockpit_camera");
        var mount = PlaneBuilder.InteriorMount(marker);
        var (camera, _) = Flight.Camera.CameraController.FirstPersonPose(Vector3.Zero, Basis.Identity, marker);
        Assert.True(mount.Basis.IsEqualApprox(Basis.Identity.Scaled(Vector3.One * PlaneBuilder.InteriorScale)), $"{plane}: mount basis {mount.Basis}");
        Assert.True((mount * marker).IsEqualApprox(camera), $"{plane}: the interior's eye lands at {mount * marker}, the camera at {camera}");
    }

    private static Vector3 GlassCentre(GameZ gamez, string plane)
    {
        var root = gamez.FindByName(plane) ?? throw new InvalidOperationException($"{plane} not in planes.zbd");
        GameZNode? interior = null;
        foreach (int child in root.Children)
        {
            if (gamez.Nodes[child].Name.Equals("cockpit1", StringComparison.OrdinalIgnoreCase))
            {
                interior = gamez.Nodes[child];
            }
        }

        Assert.NotNull(interior);
        var glass = Assert.Single(GunsightReticle.Find(gamez, interior!));
        var centre = Vector3.Zero;
        foreach (var corner in glass.Corners)
        {
            centre += corner / glass.Corners.Count;
        }

        return centre;
    }

    private static void AssertAhead(string plane, Vector3 ray)
    {
        float yaw = Mathf.RadToDeg(Mathf.Atan2(ray.X, -ray.Z));
        float pitch = Mathf.RadToDeg(Mathf.Atan2(ray.Y, new Vector2(ray.X, ray.Z).Length()));
        Assert.True(Mathf.Abs(yaw) < 1f && Mathf.Abs(pitch) < 1.5f, $"{plane}: the glass is {yaw:0.00} deg across, {pitch:0.00} deg up");
    }
}
