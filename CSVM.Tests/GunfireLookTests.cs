using System;
using System.Linq;
using CSVM.Effects;
using CSVM.Flight.Weapons;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Where <see cref="GunBarrel"/> finds a barrel's end, and how a tracer's width follows the original's
/// screen-size floor.</summary>
public class GunfireLookTests
{
    private static readonly GunfireLook.TracerShape Capped = new(28f, 0.9f, 1.8f, 4.5f, 8f, 1.6f, 3.6f);

    /// <summary>Near, the tracer has its own width. Further out the floor times its factor, up to the most metres. Past
    /// that it shrinks on the screen until the original's own floor holds it.</summary>
    [Theory]
    [InlineData(0.05f, 0.9f, 1.8f)]
    [InlineData(0.3f, 1.35f, 2.4f)]
    [InlineData(1f, 1.6f, 3.6f)]
    [InlineData(5f, 5f, 5f)]
    public void AFarTracerIsCappedInMetresAndNeverUnderTheOriginalsFloor(float floor, float width, float tip)
    {
        Assert.Equal(width, Capped.WidthAt(floor), 3);
        Assert.Equal(tip, Capped.TipAt(floor), 3);
    }

    /// <summary>The foremost ring is the end, the ring behind it is not, and a ring beside the firing line is the next
    /// barrel's.</summary>
    [Fact]
    public void TheBarrelEndsAtItsForemostRing()
    {
        var corners = Ring(0f, 0.02f, 0.3f).Concat(Ring(0f, 0.02f, 0.8f)).Concat(Ring(0.2f, 0f, 0.1f));
        var end = GunBarrel.EndAmong(corners);
        Assert.Equal(0f, end.X, 3);
        Assert.Equal(0.02f, end.Y, 3);
        Assert.Equal(0.3f, end.Z, 3);
    }

    [Fact]
    public void WithNoRingOnTheFiringLineTheFiringPointStands()
    {
        Assert.Equal(Vector3.Zero, GunBarrel.EndAmong(Ring(0f, 0f, 1.5f).Concat(Ring(0.25f, 0f, 0.2f))));
        Assert.Equal(Vector3.Zero, GunBarrel.EndAmong(Array.Empty<Vector3>()));
    }

    private static Vector3[] Ring(float x, float y, float z) => Enumerable.Range(0, 6)
        .Select(i => new Vector3(x + (0.03f * MathF.Cos(i * MathF.Tau / 6f)), y + (0.03f * MathF.Sin(i * MathF.Tau / 6f)), z)).ToArray();
}
