using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// <see cref="IGroundProbe"/> over a built world: every answer is a ray straight down through
/// <see cref="IWorldQuery"/>. A hit is water by the struck collider's surface id, as a splash reads
/// it. It is ground when it is a terrain or water sheet. Anything else a ray stops on is an
/// original node standing there, so <see cref="Occupied"/> answers true.
/// </summary>
public sealed class WorldGroundProbe : IGroundProbe
{
    /// <summary>The heights a probe ray runs between, above every chapter's highest ground and below
    /// its lowest.</summary>
    public const float Ceiling = 4000f;

    public const float Floor = -4000f;

    /// <summary>How far below a ray's first hit another body still counts as lying at its height.</summary>
    public const float SheetTie = 0.01f;

    private readonly IWorldQuery _world;
    private readonly Func<RayReport, bool> _ground;
    private readonly Func<RayReport, bool> _water;

    // One Down's answer, kept for the next: a recon and a smuggling run sample every step.
    private readonly List<RayReport> _hits = new();

    // The bodies one Down has passed. Made on the first real collider, so a stub world needs no engine.
    private Godot.Collections.Array<Rid>? _passed;

    /// <summary>A probe over <paramref name="world"/>. <paramref name="ground"/> says whether a hit is
    /// a terrain sheet and <paramref name="water"/> whether it is water.</summary>
    public WorldGroundProbe(IWorldQuery world, Func<RayReport, bool> ground, Func<RayReport, bool> water)
    {
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _ground = ground ?? throw new ArgumentNullException(nameof(ground));
        _water = water ?? throw new ArgumentNullException(nameof(water));
    }

    /// <summary>The probe over <paramref name="scene"/>'s built world. Its ground is the sheets the
    /// build kept out of the shadow maps (<see cref="SceneBuilder.ShadowlessMeshes"/>): terrain tiles
    /// with no building wall, and water. A walled city tile therefore reads as occupied.</summary>
    public static WorldGroundProbe ForScene(IWorldQuery world, SceneBuilder scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var sheets = scene.ShadowlessMeshes.ToHashSet();
        return new WorldGroundProbe(
            world,
            hit => hit.Collider?.GetParent()?.GetNodeOrNull<MeshInstance3D>("mesh") is { } mesh && sheets.Contains(mesh),
            hit => ProjectilePool.SurfaceIsWater(hit.Collider));
    }

    /// <inheritdoc/>
    /// <remarks>A hit that is not water beats water at its height (<see cref="SheetTie"/>), so a coastal
    /// tile's ground over the sea sheet reads as land.</remarks>
    public GroundSample? Sample(float x, float z)
    {
        var hits = Down(x, z);
        if (hits.Count == 0)
        {
            return null;
        }

        float? land = null;
        foreach (var hit in hits)
        {
            land = _water(hit) || land >= hit.Position.Y ? land : hit.Position.Y;
        }

        return land is { } height ? new GroundSample(height, false) : new GroundSample(hits[0].Position.Y, true);
    }

    /// <summary>Whether a ray stops on something that is neither ground nor water, with no ground or
    /// water sheet at its height. Rays fall at the centre and at eight points on each circle at half
    /// and full <paramref name="radius"/>.</summary>
    public bool Occupied(float x, float z, float radius) =>
        Points(x, z, radius).Any(p => Down(p.X, p.Y) is { Count: > 0 } hits && hits.All(hit => !_ground(hit) && !_water(hit)));

    private static IEnumerable<Vector2> Points(float x, float z, float radius)
    {
        yield return new Vector2(x, z);
        foreach (float r in new[] { radius * 0.5f, radius })
        {
            for (int i = 0; i < GroundPlacer.RingPoints; i++)
            {
                double a = Math.Tau * i / GroundPlacer.RingPoints;
                yield return new Vector2(x + (r * (float)Math.Sin(a)), z + (r * (float)Math.Cos(a)));
            }
        }
    }

    // Every body a ray down meets within SheetTie of its first hit. Coplanar sheets (a coastal tile over
    // the sea sheet) tie. One ray reports whichever the space visits first, an order every body added
    // to the space reshuffles (#427), so each answer reads the whole set.
    private List<RayReport> Down(float x, float z)
    {
        var hits = _hits;
        hits.Clear();
        _passed?.Clear();
        while (_world.Ray(new Vector3(x, Ceiling, z), new Vector3(x, Floor, z), CollisionLayers.World, _passed, out var hit)
            && (hits.Count == 0 || hits[0].Position.Y - hit.Position.Y <= SheetTie))
        {
            hits.Add(hit);
            if (hit.Collider is not CollisionObject3D body)
            {
                break;
            }

            (_passed ??= new()).Add(body.GetRid());
        }

        return hits;
    }
}
