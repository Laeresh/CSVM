using CSVM.Mech3.Files;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// Which water textures are the open-sea base sheet the Enhanced wave ocean replaces
/// (<see cref="SurfaceClass.IsOceanBaseTexture"/>). C1 and C1C paint their sea with
/// <c>water1</c>, and C1's opaque coast tiles <c>water1_trans1/2</c> sit beside it and must stay.
/// </summary>
public class OceanBaseTextureTests
{
    [Theory]
    [InlineData("wtr00000.tif")]
    [InlineData("WTR00000.TIF")]
    [InlineData("wtr00000")]
    [InlineData("water1.tif")]
    [InlineData("water1")]
    [InlineData("Water1.tif")]
    public void TheBaseSheetIsMatched(string texture) => Assert.True(SurfaceClass.IsOceanBaseTexture(texture));

    [Theory]
    [InlineData("water1_trans1.tif")]
    [InlineData("water1_trans2.tif")]
    [InlineData("water10.tif")]
    [InlineData("water2.tif")]
    [InlineData("srf0001.tif")]
    [InlineData("wakefront1.tif")]
    [InlineData("z3_foggrad.tif")]
    [InlineData("beach1.tif")]
    [InlineData("")]
    public void CoastTilesSurfAndOverlaysAreNot(string texture) => Assert.False(SurfaceClass.IsOceanBaseTexture(texture));

    // The surf ring is sea in the mask; C1's opaque coast tiles stay shore.
    [Theory]
    [InlineData("srf0001.tif")]
    [InlineData("SRF0016.TIF")]
    [InlineData("srf0001")]
    public void TheSurfRingIsMatched(string texture) => Assert.True(SurfaceClass.IsSurfTexture(texture));

    [Theory]
    [InlineData("water1_trans1.tif")]
    [InlineData("water1_trans2.tif")]
    [InlineData("wtr00003.tif")]
    [InlineData("water1.tif")]
    [InlineData("wakefront1.tif")]
    [InlineData("watersquirt.tif")]
    [InlineData("")]
    public void CoastTilesTheSheetAndWakesAreNotSurf(string texture) => Assert.False(SurfaceClass.IsSurfTexture(texture));
}
