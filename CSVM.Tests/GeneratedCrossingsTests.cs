using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Vegetation;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The roads that carry the Plains' section tracks over an open rail (<see cref="GeneratedCrossings"/>). Each gap the
/// earthwork leaves in a track is joined, by a road that crosses the rail once, square and level, off sidings and spans.
/// Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedCrossingsTests
{
    private const float Q = GeneratedWorld.MeshMetres;

    // The railed worlds of the first eight seeds.
    private static readonly Lazy<GeneratedWorld.Grid[]> Worlds = new(() =>
        Enumerable.Range(1, 8).AsParallel().AsOrdered().Select(s => GeneratedWorld.Solve(Plains(), s)!).Where(g => g.Lines?.Rail != null).ToArray());

    /// <summary>A gap in a survey line that the rail alone keeps from a track has one road from end to end. A gap left open has steep
    /// ground by it, or the rail there on a siding or a span. No other road is laid.</summary>
    [Fact]
    public void EveryJoinableGapIsJoined()
    {
        int gaps = 0, joined = 0;
        foreach (var g in Worlds.Value)
        {
            int roads = 0;
            foreach (var (a, b) in Gaps(g))
            {
                int runs = Crossings(g).Count(r => Runs(r, a, b));
                Assert.True(runs == 1 || (runs == 0 && (Steep(g, a, b) || Blocked(g, a, b))), $"seed {g.Seed} lays {runs} roads from {a} to {b}");
                roads += runs;
                gaps++;
            }
            Assert.Equal(Crossings(g).Count(), roads);
            joined += roads;
        }
        Assert.True(gaps > 10 && joined > 0.8f * gaps, $"{joined} of {gaps} gaps joined");
    }

    /// <summary>A road crosses the rail once at most, within 10 degrees of square. It crosses off every siding, bridge, viaduct and
    /// tunnel, where its ground lies within a metre of the formation. No turn is tighter than 24 m.</summary>
    [Fact]
    public void EachCrossingIsSquareLevelAndOnBuiltTrack()
    {
        int parallel = 0, crossed = 0;
        foreach (var g in Worlds.Value)
        {
            var rail = g.Lines!.Rail!;
            foreach (var road in Crossings(g))
            {
                string at = $"seed {g.Seed} road from {road.Line[0]}";
                Assert.True(GeneratedRoads.MinRadius(road.Line) > 24f, $"{at} turns on {GeneratedRoads.MinRadius(road.Line):0} m");
                var over = Crossings(road, rail);
                Assert.True(over.Count <= 1, $"{at} crosses {over.Count} times");
                foreach (var (p, along, square) in over)
                {
                    crossed++;
                    parallel += road.Line[0].DistanceTo(road.Line[^1]) > 600f ? 1 : 0;
                    Assert.True(square < 10f, $"{at} crosses {square:0} degrees off square");
                    Assert.False(rail.Unbuilt(along), $"{at} crosses on a span");
                    Assert.DoesNotContain(rail.Sidings, k => along > k.From && along < k.To);
                    Assert.DoesNotContain(rail.Bridges, k => along > k.From && along < k.To);
                    Assert.InRange(g.HeightAt(p.X, p.Y) - GeneratedLines.At(rail.Line, along).Water, -1f, 1f);
                }
            }
        }
        Assert.True(crossed > 10 && parallel > 0, $"{crossed} crossings, {parallel} of a rail that runs along its line");
    }

    /// <summary>A road starts and ends where a track stops, on the track's own way and as wide. Its picture runs on from the track's.</summary>
    [Fact]
    public void EachEndRunsOnIntoItsTrack()
    {
        foreach (var g in Worlds.Value)
        {
            foreach (var road in Crossings(g))
            {
                float half = road.Half[0];
                Assert.Contains(half, new[] { GeneratedWorld.TrackHalf, GeneratedWorld.TownRoadHalf });
                var ribbon = GeneratedCrossings.Ribbon(road, half).ToList();
                Assert.Equal(half, ribbon[0].SideA.Length(), 0.01f);
                Assert.Equal(half, ribbon[^1].SideB.Length(), 0.01f);
                foreach (var (end, next, along) in new[] { (road.Line[0], road.Line[1], road.Along[0]), (road.Line[^1], road.Line[^2], road.Along[^1]) })
                {
                    var (qx, qz) = GeneratedMap.QuadOf(g, end.X + 1f, end.Y + 1f);
                    var way = (end - next).Normalized().Round();
                    Assert.True((end - next).Normalized().Dot(way) > 0.999f, $"seed {g.Seed} road meets its track at a bend at {end}");
                    // The quad side past the end, by the quad on its high side.
                    var side = way.X != 0f ? (X: qx + (way.X < 0f ? -1 : 0), Z: qz, Dx: 0, Dz: -1) : (X: qx, Z: qz + (way.Y < 0f ? -1 : 0), Dx: -1, Dz: 0);
                    Assert.True(g.TrackAt(side.X, side.Z, side.Dx, side.Dz), $"seed {g.Seed} road ends off a track at {end}");
                    float repeats = (along - (way.X != 0f ? end.X : end.Y)) / GeneratedWorld.TrackMetresPerRepeat;
                    Assert.Equal(MathF.Round(repeats), repeats, 0.01f);
                }
            }
        }
    }

    /// <summary>The ground mesh draws the track's picture along each road, its middle on the road's middle. The map paints the road,
    /// cover keeps off it, and no telegraph pole stands in it.</summary>
    [Fact]
    public void TheWorldDrawsAndKeepsOffEachRoad()
    {
        var gz = GeneratedWorldTests.HandBuiltWorld(out _, out _, out _);
        GeneratedWorld.Apply(gz, 3, Plains());
        var g = gz.Generated()!;
        // A road that carries the town road draws its picture, and so does a side street.
        var track = new[] { "dirt_track_edge.tif", "gravel_road.tif", "gravel_road_street.tif" }.Select(n => gz.Materials.FindIndex(m => m.TextureName == n)).ToList();
        var drawn = new Dictionary<(int, int), List<(Vector2[] At, float[] V)>>();
        foreach (var mesh in gz.Meshes)
        {
            foreach (var p in mesh.Polygons)
            {
                var at = p.VertexIndices.Select(i => new Vector2(mesh.Vertices[i].X, mesh.Vertices[i].Z)).ToArray();
                var middle = at.Aggregate(Vector2.Zero, (s, c) => s + c) / at.Length;
                var quad = GeneratedMap.QuadOf(g, middle.X, middle.Y);
                foreach (var pass in p.OverlayPasses?.Where(o => track.Contains(o.MaterialIndex) && g.RoadsOn(quad.Qx, quad.Qz).Length > 0) ?? Enumerable.Empty<GameZPolygonPass>())
                {
                    if (!drawn.TryGetValue(quad, out var list))
                        drawn[quad] = list = new();
                    list.Add((at, pass.UvCoords!.Select(uv => uv.Y).ToArray()));
                }
            }
        }
        var bare = new VegetationGround.Overlays(g.Bare(VegetationGround.OverlayReachM, 0.6f));
        var poles = GeneratedTrack.Poles(g).Values.SelectMany(c => c).Select(t => new Vector2(t.Origin.X, t.Origin.Z)).ToList();
        Assert.NotEmpty(g.Roads);
        foreach (var road in g.Roads)
        {
            for (int i = 0; i + 1 < road.Line.Length; i++)
            {
                // A side street's rounded end squeezes its picture in.
                if (Math.Min(road.Half[i], road.Half[i + 1]) < road.Half.Max())
                    continue;
                var (a, b) = (road.Line[i], road.Line[i + 1]);
                int steps = (int)MathF.Ceiling(a.DistanceTo(b) / 16f);
                for (int k = 0; k < steps; k++)
                {
                    var p = a.Lerp(b, (k + 0.5f) / steps);
                    Assert.True(drawn.TryGetValue(GeneratedMap.QuadOf(g, p.X, p.Y), out var on) && on.Any(t => MathF.Abs(V(t.At, t.V, p) - 0.5f) < 0.03f), $"no track's middle drawn at {p}");
                    Assert.True(bare.Covers(new Vector3(p.X, g.HeightAt(p.X, p.Y), p.Y)), $"cover on the road at {p}");
                    Assert.True(GeneratedMap.RoadDistance(g, p.X, p.Y) < 0.1f, $"no road on the map at {p}");
                    Assert.True(GeneratedSettlements.TrackNear(g, p, 0.1f), $"no track for the trees and fences at {p}");
                }
                Assert.DoesNotContain(poles, p => Distance(p, a, b) < 4.5f);
            }
        }
    }

    /// <summary>A biome whose roads have no width lays none, though a rail crosses it. So does a Plains world with no rail.</summary>
    [Fact]
    public void NoRoadRunsWithoutARailOrAWidth()
    {
        Assert.Empty(Enumerable.Range(1, 24).Select(s => GeneratedWorld.Solve(Plains(), s)!).Where(g => g.Fielded && g.Lines?.Rail == null).Take(1).SelectMany(Crossings));
        var desert = GeneratedWorld.Solve(TileSolverTests.Desert, 17)!;
        Assert.NotNull(desert.Lines?.Rail);
        Assert.Empty(desert.Roads);
    }

    private static SeamTiles Plains() => SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, "plains.json")), BiomeProfile.Named("plains"));

    // The roads over the rail, without the towns' side streets.
    private static IEnumerable<GeneratedRoads.Road> Crossings(GeneratedWorld.Grid g) => g.Roads.Except(g.Streets);

    private static bool Runs(GeneratedRoads.Road r, Vector2 a, Vector2 b) =>
        (r.Line[0].DistanceTo(a) < 0.1f && r.Line[^1].DistanceTo(b) < 0.1f) || (r.Line[0].DistanceTo(b) < 0.1f && r.Line[^1].DistanceTo(a) < 0.1f);

    // The runs of untracked quad sides along each survey line that the rail's earthwork reaches all the way, a track at both ends.
    private static List<(Vector2 A, Vector2 B)> Gaps(GeneratedWorld.Grid g)
    {
        var gaps = new List<(Vector2, Vector2)>();
        var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
        foreach (bool alongX in new[] { true, false })
        {
            foreach (var (edge, _) in (alongX ? g.SurveyX : g.SurveyZ).Where(l => l.Level > 0))
            {
                Vector2 At(int q) => low + ((alongX ? new Vector2(edge, q) : new Vector2(q, edge)) * Q);
                bool Track(int q) => alongX ? g.TrackAt(edge, q, -1, 0) : g.TrackAt(q, edge, 0, -1);
                int last = -1;
                for (int q = 0; q < g.Quads; q++)
                {
                    if (!Track(q))
                        continue;
                    if (last >= 0 && q > last + 1 && Enumerable.Range(last + 1, q - last - 1).All(k => (alongX ? new[] { (edge - 1, k), (edge, k) } : new[] { (k, edge - 1), (k, edge) })
                        .Any(c => g.Lines!.Rail!.Near(low.X + ((c.Item1 + 0.5f) * Q), low.Y + ((c.Item2 + 0.5f) * Q), 0.71f * Q))))
                        gaps.Add((At(last + 1), At(q)));
                    last = q;
                }
            }
        }
        return gaps;
    }

    // Whether ground within 100 m of a gap climbs steeper than a track may, over 16 m along x or z.
    private static bool Steep(GeneratedWorld.Grid g, Vector2 a, Vector2 b)
    {
        var box = new Rect2(a, Vector2.Zero).Expand(b).Grow(100f);
        for (float z = box.Position.Y; z < box.End.Y; z += 16f)
        {
            for (float x = box.Position.X; x < box.End.X; x += 16f)
            {
                float h = g.HeightAt(x, z), most = 16f * g.Profile.Fields.TrackSlope;
                if (MathF.Abs(g.HeightAt(x + 16f, z) - h) > most || MathF.Abs(g.HeightAt(x, z + 16f) - h) > most)
                    return true;
            }
        }
        return false;
    }

    // Whether the rail stands on a siding or a span where it passes nearest a gap's middle.
    private static bool Blocked(GeneratedWorld.Grid g, Vector2 a, Vector2 b)
    {
        var rail = g.Lines!.Rail!;
        float along = rail.Line.Points.MinBy(p => p.At.DistanceTo((a + b) / 2f)).Along;
        return rail.Unbuilt(along) || rail.Sidings.Any(k => along > k.From - 60f && along < k.To + 60f) || rail.Bridges.Any(k => along > k.From - 60f && along < k.To + 60f);
    }

    // Where a road's middle crosses the rail's, the metres along the rail there, and the degrees off square.
    private static List<(Vector2 At, float Along, float Off)> Crossings(GeneratedRoads.Road road, GeneratedRail rail)
    {
        var found = new List<(Vector2, float, float)>();
        var pts = rail.Line.Points;
        for (int i = 0; i + 1 < road.Line.Length; i++)
        {
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                var (p, e, u, f) = (road.Line[i], road.Line[i + 1] - road.Line[i], pts[k].At, pts[k + 1].At - pts[k].At);
                float den = e.Cross(f), s = (u - p).Cross(f) / den, t = (u - p).Cross(e) / den;
                if (s >= 0f && s < 1f && t >= 0f && t < 1f)
                    found.Add((p + (e * s), pts[k].Along + (t * f.Length()), Mathf.RadToDeg(MathF.Asin(MathF.Abs(e.Normalized().Dot(f.Normalized()))))));
            }
        }
        return found;
    }

    // The picture's v at p on a convex piece, NaN off it.
    private static float V(Vector2[] at, float[] v, Vector2 p)
    {
        for (int k = 1; k + 1 < at.Length; k++)
        {
            var (e, f, d) = (at[k] - at[0], at[k + 1] - at[0], p - at[0]);
            float den = e.Cross(f), s = d.Cross(f) / den, t = e.Cross(d) / den;
            if (s >= -1e-3f && t >= -1e-3f && s + t <= 1.001f)
                return v[0] + (s * (v[k] - v[0])) + (t * (v[k + 1] - v[0]));
        }
        return float.NaN;
    }

    private static float Distance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        return p.DistanceTo(a + (ab * (ab.LengthSquared() > 0f ? Math.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f) : 0f)));
    }
}
