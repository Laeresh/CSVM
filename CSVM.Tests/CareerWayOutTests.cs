using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>A win with no hookup ends at the map's edge. The way out stands inside the nearest edge whose line is
/// still ahead of the captain, and the HUD names its compass side. Crossing that edge's inset line alone ends the sortie.</summary>
public class CareerWayOutTests
{
    private const float Inset = CareerDirector.ExitInsetM;

    // A 10 km map from (-5000, -5000) to (5000, 5000) on X and Z.
    private static readonly Rect2 Map = new(-5000f, -5000f, 10000f, 10000f);

    [Theory]
    [InlineData(-4000f, 1000f, -5000f + Inset, 1000f, MapEdge.West)]
    [InlineData(4000f, 1000f, 5000f - Inset, 1000f, MapEdge.East)]
    [InlineData(500f, -4200f, 500f, -5000f + Inset, MapEdge.North)]
    [InlineData(500f, 4200f, 500f, 5000f - Inset, MapEdge.South)]
    public void TheWayOut_StandsInsideTheNearestEdge_AtTheCaptainsHeight(float x, float z, float wantX, float wantZ, MapEdge edge)
    {
        var (at, side) = CareerDirector.EdgePoint(Map, new Vector3(x, 420f, z), Inset);
        Assert.Equal((new Vector3(wantX, 420f, wantZ), edge), (at, side));
        Assert.True(CareerDirector.PastEdge(Map, at, Inset, side), "the point itself is on the inset line");
    }

    [Fact]
    public void ACaptainAlreadyPastALine_IsSentToTheNearestLineStillAhead()
    {
        // Past the south line, 4800 m down, the south is no flight: the east line, 4000 m off, is nearer than the west.
        var (at, side) = CareerDirector.EdgePoint(Map, new Vector3(500f, 300f, 4800f), Inset);
        Assert.Equal(MapEdge.East, side);
        Assert.Equal(new Vector3(5000f - Inset, 300f, 5000f - Inset), at);
        Assert.False(CareerDirector.PastEdge(Map, new Vector3(500f, 300f, 4800f), Inset, side));
        Assert.Equal("LEAVE THE AREA TO THE EAST", CareerDirector.LeaveLine(side));

        // Past two lines in a corner, the nearer of the other two.
        Assert.Equal(MapEdge.North, CareerDirector.EdgePoint(Map, new Vector3(4900f, 300f, 4700f), Inset).Edge);
    }

    [Fact]
    public void OnlyCrossingTheChosenEdgesLine_EndsIt()
    {
        Assert.False(CareerDirector.PastEdge(Map, new Vector3(0f, 300f, 0f), Inset, MapEdge.East));
        Assert.False(CareerDirector.PastEdge(Map, new Vector3(5000f - Inset - 1f, 300f, 0f), Inset, MapEdge.East));
        Assert.True(CareerDirector.PastEdge(Map, new Vector3(5000f - Inset + 1f, 300f, 0f), Inset, MapEdge.East));
        Assert.False(CareerDirector.PastEdge(Map, new Vector3(0f, 300f, -6000f), Inset, MapEdge.East));
        Assert.True(CareerDirector.PastEdge(Map, new Vector3(0f, 300f, -6000f), Inset, MapEdge.North));
    }
}
