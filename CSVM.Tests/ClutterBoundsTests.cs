using System;
using CSVM.Mech3.Scene;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary><c>ClutterInstances.Transformed</c> stands in for GodotSharp's <c>Transform3D * Aabb</c> in a
/// load's cell cut. A cell's offset is its bounds' centre, so the stand-in must match to the bit.</summary>
[Trait("Tier", "Quick")]
public class ClutterBoundsTests
{
    [Fact]
    public void MatchesGodotsOperatorToTheBit()
    {
        var rng = new Random(441);
        float R(float scale) => (float)(rng.NextDouble() * 2 - 1) * scale;
        for (int n = 0; n < 20000; n++)
        {
            var basis = new Basis(new Vector3(R(1), R(1), R(1)).Normalized(), R(3.2f)).Scaled(new Vector3(R(4), R(4), R(4)));
            if (n % 10 == 0)
                basis = basis.Scaled(Vector3.Zero);
            var t = new Transform3D(basis, new Vector3(R(9000), R(300), R(9000)));
            var box = new Aabb(new Vector3(R(20), R(5), R(20)), new Vector3(Math.Abs(R(40)), Math.Abs(R(30)), Math.Abs(R(40))));
            var expected = t * box;
            var actual = ClutterInstances.Transformed(t, box.Position, box.Position + box.Size);
            Assert.Equal(Bits(expected.Position), Bits(actual.Position));
            Assert.Equal(Bits(expected.Size), Bits(actual.Size));
        }
    }

    private static (int, int, int) Bits(Vector3 v) =>
        (BitConverter.SingleToInt32Bits(v.X), BitConverter.SingleToInt32Bits(v.Y), BitConverter.SingleToInt32Bits(v.Z));
}
