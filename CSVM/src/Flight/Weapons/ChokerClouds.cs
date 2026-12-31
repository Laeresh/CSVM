using System.Collections.Generic;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>The choker clouds the <c>TANGLER</c> hook leaves at each burst (<c>FUN_004b94e0</c>'s list,
/// <c>DAT_0071db9c</c>), for the <see cref="ProjectilePool"/> that owns them. Each chokes every aircraft inside its
/// radius for its <c>TIME</c>.</summary>
internal sealed class ChokerClouds
{
    private readonly IReadOnlyList<IAircraftBody> _aircraft;
    private readonly List<Cloud> _clouds = new();

    /// <summary>Clouds over the pool's own roster, read live.</summary>
    public ChokerClouds(IReadOnlyList<IAircraftBody> aircraft)
    {
        _aircraft = aircraft;
    }

    /// <summary>Leaves the cloud of <paramref name="weapon"/> at a burst. Its <c>RADIUS</c> squared is the catch test
    /// (<c>FUN_004b94e0</c> squares it once) and the shared <c>TIME</c> its life. Nothing excludes the shooter, so a
    /// pilot flying into their own cloud is choked like anyone else.</summary>
    public void Leave(WeaponDef weapon, Vector3 point)
    {
        float radius = weapon.Tangler?.Radius ?? TanglerData.DefaultRadius;
        _clouds.Add(new Cloud
        {
            Centre = point,
            RadiusRaw = radius,
            RadiusSq = radius * radius,
            Remaining = weapon.Tangler?.Time ?? TanglerData.DefaultTime,
        });
    }

    /// <summary>One step of every cloud (<c>FUN_004b96d0</c> over <c>FUN_004b9590</c>), whose life runs down first. While
    /// any is left, every in-play aircraft whose ORIGIN sits inside the radius takes the choke for
    /// <see cref="TanglerChoke.Duration"/> of its squared origin distance. The distance is to the vehicle position, not
    /// its hull, which is what leaves the 13 s zone a few metres wide.</summary>
    public void Step(float dt, (float Min, float Max) engineDead)
    {
        for (int i = _clouds.Count - 1; i >= 0; i--)
        {
            var cloud = _clouds[i];
            cloud.Remaining -= dt;
            if (cloud.Remaining <= 0f)
            {
                _clouds.RemoveAt(i);
                continue;
            }

            // Indexed: a foreach over the interface allocates its enumerator.
            for (int a = 0; a < _aircraft.Count; a++)
            {
                var rig = _aircraft[a].Rig;
                if (!rig.Shootable)
                    continue;
                float distanceSq = rig.WorldPosition.DistanceSquaredTo(cloud.Centre);
                if (distanceSq >= cloud.RadiusSq)
                    continue;
                rig.TryChokeEngine(TanglerChoke.Duration(distanceSq, cloud.RadiusRaw, engineDead.Min, engineDead.Max));
            }
        }
    }

    /// <summary>Appends the live clouds as (centre, seconds left), in spawn order.</summary>
    public void Collect(List<(Vector3 Centre, float Remaining)> into)
    {
        foreach (var cloud in _clouds)
            into.Add((cloud.Centre, cloud.Remaining));
    }

    /// <summary>Drops every cloud.</summary>
    public void Clear() => _clouds.Clear();

    // One cloud (FUN_004b94e0's 0x1c-byte object): the burst it was left at and its remaining TIME.
    // It keeps its RADIUS both raw (the duration's denominator) and squared (the catch test).
    private sealed class Cloud
    {
        public Vector3 Centre;
        public float RadiusRaw;
        public float RadiusSq;
        public float Remaining;
    }
}
