using System;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Vegetation;
using CSVM.Session.Career;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The road from a harbour to its world's fort or ruin (<see cref="GeneratedPortRoad"/>).</summary>
public class GeneratedPortRoadTests
{
    private readonly ITestOutputHelper _output;

    public GeneratedPortRoadTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData("desert", true, 18)]
    [InlineData("islands", false, 8)]
    [InlineData("islands", false, 22)]
    public void ARoadRunsFromThePortToAFortOrARuin(string biome, bool coast, int seed)
    {
        var tiles = RailedWorlds.Tiles(biome);
        var g = GeneratedWorld.Solve(tiles, seed, null, coast)!;
        Assert.True(AssertRoad(g, $"{biome} {seed}"));
        var road = g.Roads.Single();
        _output.WriteLine($"{biome} {seed}: {road.Along[^1]:0} m, {road.Line.Length} samples");

        // The map paints it and growth keeps off it, by the metres the profile clears beside it.
        var bare = new VegetationGround.Overlays(g.Bare(VegetationGround.OverlayReachM, 0.6f));
        var ways = new HangarFootprints(g.Ways());
        float beside = road.Half.Max() + tiles.Profile!.Roads.Keep;
        for (int i = 0; i + 1 < road.Line.Length; i++)
        {
            var p = road.Line[i].Lerp(road.Line[i + 1], 0.5f);
            var side = (road.Line[i + 1] - road.Line[i]).Normalized().Orthogonal();
            Assert.True(GeneratedMap.RoadDistance(g, p.X, p.Y) < 0.1f, $"no road on the map at {p}");
            Assert.True(bare.Covers(new Vector3(p.X, g.HeightAt(p.X, p.Y), p.Y)), $"cover on the road at {p}");
            Assert.True(GeneratedSettlements.TrackNear(g, p, ClearGround.CrateReach), $"no road for crates and dumps at {p}");
            float reach = Math.Min(beside, beside - road.Half.Max() + Math.Min(road.Half[i], road.Half[i + 1]));
            Assert.True(ways.Covers((p + (side * (reach - 0.2f))).X, (p + (side * (reach - 0.2f))).Y), $"growth by the road at {p}");
        }

        // A saved grid lays the same road.
        Assert.Equal(road.Line, GeneratedWorld.Solve(RailedWorlds.Tiles(biome), seed, null, coast, g.Saved)!.Roads.Single().Line);
    }

    /// <summary>The same on a second world of the desert's coast.</summary>
    [Theory]
    [Trait("Tier", "Release")]
    [InlineData("desert", true, 22)]
    public void ARoadRunsFromThePortToAFortOrARuin_OnMoreWorlds(string biome, bool coast, int seed) => ARoadRunsFromThePortToAFortOrARuin(biome, coast, seed);

    [Fact]
    public void TheGroundDrawsTheRoad()
    {
        var gz = GeneratedWorldTests.IslandWorld(RailedWorlds.Tiles("islands"), 8);
        var g = gz.Generated()!;
        int track = gz.Materials.FindIndex(m => m.TextureName == "island_track.tif");
        var drawn = gz.Meshes.SelectMany(m => m.Polygons.Where(p => p.OverlayPasses?.Any(o => o.MaterialIndex == track) ?? false)
            .Select(p => p.VertexIndices.Select(i => new Vector2(m.Vertices[i].X, m.Vertices[i].Z)).ToArray())).ToList();
        var road = g.Roads.Single();
        foreach (var p in road.Line)
        {
            Assert.Contains(drawn, at => at.Any(c => c.DistanceTo(p) < GeneratedWorld.MeshMetres));
        }
        Assert.All(drawn, at => Assert.True(GeneratedMap.RoadDistance(g, at.Average(c => c.X), at.Average(c => c.Y)) <= road.Half.Max() + 0.1f));
    }

    [Fact]
    public void APortWithNothingInReachHasNoRoad()
    {
        var g = GeneratedWorld.Solve(RailedWorlds.Tiles("islands"), 27)!;
        Assert.Contains(g.SetPieces, s => s.Kind == SetPieceKind.Fort);
        Assert.False(AssertRoad(g, "islands 27"));
    }

    /// <summary>Whether a world's harbour has a road, which then holds the rules. It runs from an end of the back street to the
    /// front of a fort or ruin. It lies on open ground, turns no tighter than the profile's radius and climbs at most
    /// one in five. The ground under the piece stays level.</summary>
    internal static bool AssertRoad(GeneratedWorld.Grid g, string world)
    {
        if (g.SetPieces.SingleOrDefault(s => s.Kind == SetPieceKind.Harbour) is not { } port || g.Roads.Count == 0)
        {
            return false;
        }
        var road = Assert.Single(g.Roads);
        var (low, high) = SetPieceKit.BackStreetEnds;
        Assert.Contains(new[] { port.At(low.X, low.Y), port.At(high.X, high.Y) }, e => e.DistanceTo(road.Line[0]) < 0.1f);
        var piece = g.SetPieces.Where(s => s.Kind is SetPieceKind.Fort or SetPieceKind.Ruin).MinBy(s => Front(s).DistanceTo(road.Line[^1]))!;
        Assert.True(Front(piece).DistanceTo(road.Line[^1]) < 12f, $"{world}: the road ends {Front(piece).DistanceTo(road.Line[^1]):0} m from the {piece.Kind}");
        Assert.True(GeneratedRoads.MinRadius(road.Line) >= g.Profile.Roads.TurnRadius - 0.1f, $"{world}: the road turns on {GeneratedRoads.MinRadius(road.Line):0} m");

        float ground = g.HeightAt(piece.Box.GetCenter().X, piece.Box.GetCenter().Y);
        for (int k = 0; k < 25; k++)
        {
            var p = piece.Box.Position + (new Vector2(k % 5, k / 5) / 4f * piece.Box.Size);
            Assert.True(MathF.Abs(g.HeightAt(p.X, p.Y) - ground) < 0.05f, $"{world}: the {piece.Kind}'s ground is not level at {p}");
        }
        for (int i = 0; i + 1 < road.Line.Length; i++)
        {
            var (a, b) = (road.Line[i], road.Line[i + 1]);
            int parts = (int)MathF.Ceiling(a.DistanceTo(b) / 16f);
            for (int k = 0; k < parts; k++)
            {
                var (p, q) = (a.Lerp(b, (float)k / parts), a.Lerp(b, (k + 1f) / parts));
                float slope = MathF.Abs(g.HeightAt(p.X, p.Y) - g.HeightAt(q.X, q.Y)) / p.DistanceTo(q);
                Assert.True(slope <= 0.201f, $"{world}: the road climbs {slope:0.00} at {p}");
                Assert.False(g.WaterAt(p.X, p.Y) || g.RockAt(p.X, p.Y) || g.PadAt(p.X, p.Y) || (g.Lines?.Near(p.X, p.Y, 0f) ?? false), $"{world}: the road leaves open ground at {p}");
                Assert.True(port.Box.Grow(12f).HasPoint(p) || piece.Box.Grow(12f).HasPoint(p) || g.OpenAt(p.X, p.Y, 0f), $"{world}: the road runs over a wash or a landform at {p}");
            }
        }
        return true;

        Vector2 Front(SetPiece s) => s.At(0.5f * s.Size.X, s.Size.Y - 8f);
    }
}
