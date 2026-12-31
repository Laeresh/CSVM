using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>An aircraft's physics body as a round meets it. It answers the fuse's and the blast's geometry against the
/// collision hulls and takes the hit. <c>Airframe.AircraftBody</c> is the one implementation, so a struck collider
/// that is one of these is an aircraft and nothing else is.</summary>
public interface IAircraftBody
{
    /// <summary>The body as the collider a query reports.</summary>
    CollisionObject3D Node { get; }

    /// <summary>The aircraft it belongs to.</summary>
    ICombatAircraft Rig { get; }

    /// <summary>The identity of the rounds that aircraft fires.</summary>
    int PlayerIndex { get; }

    /// <summary>Radius of a sphere at the body origin that contains every collision hull.</summary>
    float BoundRadius { get; }

    /// <summary>The body's own RID as an exclusion list. ⚠ One shared list, so a caller never changes it.</summary>
    Godot.Collections.Array<Rid> ExcludeSelf { get; }

    /// <summary>The hull nearest a world point: its shape index, or -1 with no hulls. The distance is to its
    /// surface, 0 inside, and the point is the nearest on that surface.</summary>
    int NearestShape(Vector3 worldPoint, out float distance, out Vector3 nearestPoint);

    /// <summary>The closest approach of a swept segment to the hulls: the distance, the segment fraction where it
    /// occurs and the nearest surface point there.</summary>
    float SegmentDistance(Vector3 from, Vector3 to, out float t, out Vector3 nearestPoint);

    /// <summary>One hit on the struck shape. <paramref name="damageScale"/> is a blast's falloff share, 1 for a direct
    /// round.</summary>
    void TakeProjectileHit(WeaponDef weapon, Vector3 point, int shapeIdx, int shooter, float damageScale = 1f);
}
