using Godot;

namespace CSVM.Utils;

/// <summary>The ray half of the seam onto the live physics world, for a caller that asks for a
/// line of sight and nothing else. <c>Flight.Airframe.IWorldQuery</c> adds the two questions about
/// an airframe's parts, and its adapter answers both.</summary>
public interface IRayQuery
{
    /// <summary>Casts one ray from <paramref name="from"/> to <paramref name="to"/>, masked and
    /// with <paramref name="exclude"/> excluded. False (default report) when nothing is in the
    /// way.</summary>
    bool Ray(Vector3 from, Vector3 to, uint mask, Godot.Collections.Array<Rid>? exclude,
        out RayReport report);
}

/// <summary>A ray's answer: where and along what normal it stopped, and the struck collider. The
/// collider is null off world geometry with no live node, or when nothing was hit.</summary>
public readonly record struct RayReport(Vector3 Position, Vector3 Normal, Node? Collider);
