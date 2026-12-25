using System;
using Godot;

namespace CSVM.Display;

/// <summary>One headset eye as a frame is drawn with: its camera in the world and its projection. The
/// projection's near and far planes are nominal, so read directions and screen places from it, never depth.</summary>
public readonly record struct StereoEye(Transform3D Camera, Projection Lens);

/// <summary>
/// Hands on the eyes a headset's frame is drawn with, before any viewport of that frame draws. A
/// target the frame reads can then be traced from the very same cameras. <c>Launch/XrEyeFeed.cs</c>
/// publishes them; <c>Session/World/VolumetricClouds.cs</c> aims its march with the one view that holds both.
/// </summary>
public static class StereoEyes
{
    /// <summary>The nominal near plane of a published eye's projection, metres.</summary>
    public const float NearM = 0.1f;

    /// <summary>The nominal far plane of a published eye's projection, metres.</summary>
    public const float FarM = 10000f;

    /// <summary>Raised once a frame with the left and the right eye. ⚠ It runs on the render thread. A handler
    /// writes through <see cref="RenderingServer"/> alone and touches no node or resource.</summary>
    public static event Action<StereoEye, StereoEye>? Located;

    /// <summary>Gets a value indicating whether anything takes the eyes.</summary>
    public static bool Wanted => Located != null;

    /// <summary>Raises <see cref="Located"/>.</summary>
    public static void Publish(in StereoEye left, in StereoEye right) => Located?.Invoke(left, right);

    /// <summary>The one view midway between the eyes that sees every direction either of them does. The scale is
    /// its width and height over the left eye's: a target that much larger keeps the eye's own detail. It holds
    /// no parallax between the eyes, so trace only what stands far off from it.</summary>
    public static (StereoEye View, Vector2 Scale) Span(in StereoEye left, in StereoEye right)
    {
        var turn = left.Camera.Basis.GetRotationQuaternion().Slerp(right.Camera.Basis.GetRotationQuaternion(), 0.5f);
        var camera = new Transform3D(new Basis(turn), left.Camera.Origin.Lerp(right.Camera.Origin, 0.5f));
        var (leftLow, leftHigh) = Reach(left, camera.Basis);
        var (rightLow, rightHigh) = Reach(right, camera.Basis);
        var (ownLow, ownHigh) = Reach(left, left.Camera.Basis);
        var low = leftLow.Min(rightLow);
        var high = leftHigh.Max(rightHigh);
        var lens = Projection.CreateFrustum(low.X * NearM, high.X * NearM, low.Y * NearM, high.Y * NearM, NearM, FarM);
        return (new StereoEye(camera, lens), (high - low) / (ownHigh - ownLow));
    }

    // The eye's picture corners as slopes off the axis of a view turned by `basis`: the lowest and the highest.
    private static (Vector2 Low, Vector2 High) Reach(in StereoEye eye, in Basis basis)
    {
        var inverse = eye.Lens.Inverse();
        var into = basis.Inverse() * eye.Camera.Basis;
        var low = Vector2.Inf;
        var high = -Vector2.Inf;
        for (int corner = 0; corner < 4; corner++)
        {
            var at = inverse * new Vector4((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, 1f, 1f);
            var ray = into * new Vector3(at.X / at.W, at.Y / at.W, at.Z / at.W);
            var slope = new Vector2(ray.X, ray.Y) / -ray.Z;
            low = low.Min(slope);
            high = high.Max(slope);
        }

        return (low, high);
    }
}
