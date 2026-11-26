using CSVM.Mech3;
using Xunit;

namespace CSVM.Tests;

/// <summary>The generated desert heightfield (<see cref="DesertTerrain"/>). A seed gives the same
/// ground every time, with the basins, mesas and steep sides the biome names. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class DesertTerrainTests
{
    /// <summary>One seed builds one grid, sample for sample; another seed builds other ground.</summary>
    [Fact]
    public void ASeedRebuildsTheSameGround()
    {
        var a = DesertTerrain.Generate(7, halfExtent: 2000f, spacing: 50f);
        var b = DesertTerrain.Generate(7, halfExtent: 2000f, spacing: 50f);
        var c = DesertTerrain.Generate(8, halfExtent: 2000f, spacing: 50f);
        bool differs = false;
        for (int j = 0; j < a.Samples; j++)
        {
            for (int i = 0; i < a.Samples; i++)
            {
                Assert.Equal(a.At(i, j), b.At(i, j));
                differs |= a.At(i, j) != c.At(i, j);
            }
        }
        Assert.True(differs);
    }

    /// <summary>Most of a 16 km world is basin near the floor height and some is mesa top well
    /// above it. Somewhere a mesa side is steeper than 45 degrees.</summary>
    [Fact]
    public void TheGroundHasBasinsMesasAndCliffs()
    {
        var t = DesertTerrain.Generate(1);
        int basin = 0;
        int mesa = 0;
        float steepest = 0f;
        for (int j = 0; j < t.Samples; j++)
        {
            for (int i = 0; i < t.Samples; i++)
            {
                float h = t.At(i, j);
                basin += h < DesertTerrain.BasinHeight + 30f ? 1 : 0;
                mesa += h > DesertTerrain.BasinHeight + 80f ? 1 : 0;
                steepest = System.Math.Max(steepest, t.SlopeAt(i, j));
            }
        }
        int all = t.Samples * t.Samples;
        Assert.InRange(basin, all / 2, all);
        Assert.InRange(mesa, all / 50, all / 3);
        Assert.True(steepest > 1f, $"steepest slope {steepest:0.00}");
    }
}
