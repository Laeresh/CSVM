using System;
using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Session.Career;
using CSVM.Utils;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The placer's probe over a fake world. A ray straight down gives the height and off the
/// world answers null. Anything a ray meets that is neither ground nor water occupies the spot.</summary>
public class WorldGroundProbeTests
{
    [Fact]
    public void Sample_ReadsTheHitStraightBelow()
    {
        var world = new Stub(p => p.X < 0f ? null : 12f);
        var probe = new WorldGroundProbe(world, _ => true, hit => hit.Position.Z > 100f);

        Assert.Equal(new GroundSample(12f, false), probe.Sample(5f, 5f));
        Assert.Equal(new GroundSample(12f, true), probe.Sample(5f, 200f));
        Assert.Null(probe.Sample(-5f, 5f));
        Assert.Equal(new Vector3(5f, WorldGroundProbe.Ceiling, 200f), world.Rays[1].From);
        Assert.Equal(new Vector3(5f, WorldGroundProbe.Floor, 200f), world.Rays[1].To);
    }

    [Fact]
    public void Occupied_FindsANodeAnywhereOnTheFootprint()
    {
        // A shed 30 m east of the centre, which only the full-radius circle reaches.
        static bool Shed(RayReport hit) => !(Math.Abs(hit.Position.X - 30f) < 3f && Math.Abs(hit.Position.Z) < 3f);
        var probe = new WorldGroundProbe(new Stub(_ => 0f), Shed, _ => false);

        Assert.True(probe.Occupied(0f, 0f, 30f));
        Assert.False(probe.Occupied(0f, 0f, 20f));
        Assert.False(probe.Occupied(0f, 200f, 30f));
    }

    [Fact]
    public void Occupied_IgnoresWaterAndTheEdgeOfTheWorld()
    {
        var probe = new WorldGroundProbe(new Stub(p => p.X > 10f ? null : 0f), _ => false, hit => hit.Position.X < 0f);

        // West of the centre is water, east past 10 m is off the world; only the centre is a node.
        Assert.True(probe.Occupied(0f, 0f, 20f));
        Assert.False(probe.Occupied(-40f, 0f, 20f));
    }

    // A world whose ground height at (x, z) the function gives, null off the world.
    private sealed class Stub : IWorldQuery
    {
        private readonly Func<Vector2, float?> _height;

        public Stub(Func<Vector2, float?> height) => _height = height;

        public List<(Vector3 From, Vector3 To)> Rays { get; } = new();

        public bool Ray(Vector3 from, Vector3 to, uint mask, Godot.Collections.Array<Rid>? exclude, out RayReport report)
        {
            Rays.Add((from, to));
            float? y = _height(new Vector2(from.X, from.Z));
            report = y is { } h ? new RayReport(new Vector3(from.X, h, from.Z), Vector3.Up, null) : default;
            return y != null;
        }

        public bool Sweep(IReadOnlyList<PlaneCollider.Part> parts, Transform3D baseTransform, Vector3 motion,
            uint mask, Godot.Collections.Array<Rid>? exclude, out SweepReport report)
        {
            report = default;
            return false;
        }

        public bool Overlaps(IReadOnlyList<PlaneCollider.Part> parts, Transform3D pose, uint mask, Godot.Collections.Array<Rid>? exclude) => false;
    }
}
