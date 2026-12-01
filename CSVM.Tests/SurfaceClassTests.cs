using CSVM.Mech3;
using Xunit;

namespace CSVM.Tests;

/// <summary><see cref="SceneBuilder.ClassifySurface"/>, which the world and clutter builds call per surface.</summary>
[Trait("Tier", "Quick")]
public class SurfaceClassTests
{
    [Theory]
    [InlineData("water1.tif", "water")]
    [InlineData("WTR0003", "water")]
    [InlineData("srf0001", "water")]
    [InlineData("wakefront", "water")]
    [InlineData("water_shadow", "water")]
    [InlineData("splash_shadow", "water")]
    [InlineData("bldgshadow", null)]
    [InlineData("hangar2", "buildings")]
    [InlineData("bld_wall", "buildings")]
    [InlineData("cblock3", "buildings")]
    [InlineData("Empire1", "buildings")]
    [InlineData("chrysler2", "buildings")]
    [InlineData("tile_roof", "buildings")]
    [InlineData("grass01", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ClassifiesByTextureName(string? texture, string? expected) =>
        Assert.Equal(expected, SceneBuilder.ClassifySurface(texture));
}
