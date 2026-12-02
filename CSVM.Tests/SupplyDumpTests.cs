using System;
using System.Linq;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>A supply dump's drawn layout (<see cref="SupplyDump.Layout"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class SupplyDumpTests
{
    /// <summary>A seed always draws the same layout, and layouts vary. The counted stack stands at the middle with another
    /// stack. Every part lies within 9 m of each stack, its full blast, and inside the dump's 19 m footprint.</summary>
    [Fact]
    public void LayoutsVaryAndHoldTheChain()
    {
        var shapes = new System.Collections.Generic.HashSet<string>();
        for (int seed = 0; seed < 200; seed++)
        {
            var parts = SupplyDump.Layout(seed);
            Assert.Equal(parts, SupplyDump.Layout(seed));
            Assert.Equal(("crate_stack", 0f, 0f), (parts[0].Model, parts[0].X, parts[0].Z));
            var stacks = parts.Where(p => p.Model == "crate_stack").ToList();
            Assert.InRange(stacks.Count, 2, 3);
            foreach (var p in parts)
            {
                Assert.All(stacks, s => Assert.True(MathF.Sqrt(((p.X - s.X) * (p.X - s.X)) + ((p.Z - s.Z) * (p.Z - s.Z))) <= 9.001f, $"seed {seed}: {p.Model} off a stack's blast"));
                Assert.True(MathF.Sqrt((p.X * p.X) + (p.Z * p.Z)) + 2.6f < 19f);
            }
            shapes.Add(string.Join(",", parts.Select(p => p.Model)));
        }
        Assert.True(shapes.Count > 10, $"{shapes.Count} part lists");
    }
}
