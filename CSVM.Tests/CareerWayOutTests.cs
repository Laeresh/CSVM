using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>A win with no hookup ends at the map's edge. The way out stands inside the edge nearest the captain,
/// and crossing that inset line ends the sortie.</summary>
public class CareerWayOutTests
{
    private const float Inset = CareerDirector.ExitInsetM;

    // A 10 km map from (-5000, -5000) to (5000, 5000) on X and Z.
    private static readonly Rect2 Map = new(-5000f, -5000f, 10000f, 10000f);

    [Theory]
    [InlineData(-4000f, 1000f, -5000f + Inset, 1000f)]
    [InlineData(4000f, 1000f, 5000f - Inset, 1000f)]
    [InlineData(500f, -4200f, 500f, -5000f + Inset)]
    [InlineData(500f, 4800f, 500f, 5000f - Inset)]
    public void TheWayOut_StandsInsideTheNearestEdge_AtTheCaptainsHeight(float x, float z, float wantX, float wantZ)
    {
        var at = CareerDirector.EdgePoint(Map, new Vector3(x, 420f, z), Inset);
        Assert.Equal(new Vector3(wantX, 420f, wantZ), at);
        Assert.True(CareerDirector.PastEdge(Map, at, Inset), "the point itself is on the inset line");
    }

    [Fact]
    public void OnlyCrossingTheInsetLine_EndsIt()
    {
        Assert.False(CareerDirector.PastEdge(Map, new Vector3(0f, 300f, 0f), Inset));
        Assert.False(CareerDirector.PastEdge(Map, new Vector3(5000f - Inset - 1f, 300f, 0f), Inset));
        Assert.True(CareerDirector.PastEdge(Map, new Vector3(5000f - Inset + 1f, 300f, 0f), Inset));
        Assert.True(CareerDirector.PastEdge(Map, new Vector3(0f, 300f, -6000f), Inset));
    }
}
