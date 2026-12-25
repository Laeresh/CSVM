namespace CSVM.Flight.Airframe;

/// <summary>The named physics collision layers, the one place a layer bit is assigned a
/// meaning. World colliders stay on Godot's default layer 1 (<see cref="World"/>) and assign none,
/// but a zeppelin's hull adds <see cref="MovingHull"/>. Flying aircraft bodies
/// (<see cref="AircraftBody"/>) carry <see cref="Aircraft"/>, so each query chooses whether
/// planes are solid to it. The airframe sweep and the projectile hit test read
/// <see cref="WorldAndAircraft"/>. World-only probes (placement picks, blast spheres,
/// proximity fuses) read <see cref="World"/> and stay blind to planes on purpose.
/// ⚠ Godot's default query mask is ALL layers: a query that must not see planes has to say
/// <see cref="World"/> explicitly.</summary>
public static class CollisionLayers
{
    /// <summary>Layer 1, every static world collider (the engine default; nothing assigns
    /// it explicitly, which is what keeps the pre-aircraft world on it).</summary>
    public const uint World = 1;

    /// <summary>Layer 2, flying aircraft bodies.</summary>
    public const uint Aircraft = 1 << 1;

    /// <summary>Layer 3, a zeppelin hull's bodies beside <see cref="World"/>, for the one ray that asks
    /// about a moving hull alone (<see cref="Airframe.MovingHull"/>).</summary>
    public const uint MovingHull = 1 << 2;

    /// <summary>The mask for a query that treats planes as solid alongside the world.</summary>
    public const uint WorldAndAircraft = World | Aircraft;
}
