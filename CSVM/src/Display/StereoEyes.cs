using System;
using Godot;

namespace CSVM.Display;

/// <summary>One headset eye as a frame is drawn with: its camera in the world and its projection. The
/// projection's near and far planes are nominal, so read directions and screen places from it, never depth.</summary>
public readonly record struct StereoEye(Transform3D Camera, Projection Lens);

/// <summary>
/// Hands on the eyes a headset's frame is drawn with, before any viewport of that frame draws. A
/// target the frame reads can then be traced from the very same cameras. <c>Launch/XrEyeFeed.cs</c>
/// publishes them; <c>Session/World/VolumetricClouds.cs</c> aims each eye's march with them.
/// </summary>
public static class StereoEyes
{
    /// <summary>Raised once a frame with the left and the right eye. ⚠ It runs on the render thread. A handler
    /// writes through <see cref="RenderingServer"/> alone and touches no node or resource.</summary>
    public static event Action<StereoEye, StereoEye>? Located;

    /// <summary>Gets a value indicating whether anything takes the eyes.</summary>
    public static bool Wanted => Located != null;

    /// <summary>Raises <see cref="Located"/>.</summary>
    public static void Publish(in StereoEye left, in StereoEye right) => Located?.Invoke(left, right);
}
