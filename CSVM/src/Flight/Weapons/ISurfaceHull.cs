using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>One surface hull, a boat or a truck, as the weapons and the target cycle read it.
/// <c>Ai.SurfaceVehicle</c> is the one implementation.</summary>
public interface ISurfaceHull
{
    /// <summary>The roster name, what a selection is matched and logged by.</summary>
    string Name { get; }

    /// <summary>The name its marker prints.</summary>
    string MarkerName { get; }

    /// <summary>The hull's scene node.</summary>
    Node3D Body { get; }

    /// <summary>The team it was built on, or null for a neutral hull.</summary>
    int? Team { get; }

    /// <summary>Whether it still waits to be woken.</summary>
    bool Inert { get; }

    /// <summary>Whether it is destroyed.</summary>
    bool IsDestroyed { get; }

    /// <summary>The point it is aimed at and measured to.</summary>
    Vector3 Centre { get; }

    /// <summary>Its velocity, m/s.</summary>
    Vector3 Velocity { get; }
}
