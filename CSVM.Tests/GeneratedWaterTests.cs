using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The inland water over a ridge-and-valley world's lines (<see cref="GeneratedWater"/>), and a lake flooded behind
/// the river's narrowest valley (<see cref="GeneratedLines.Flood"/>). One world, flooded once.</summary>
[Trait("Tier", "Quick")]
public class GeneratedWaterTests
{
    private const float Rise = 20f;

    private static readonly Lazy<(GeneratedWorld.Grid Grid, GeneratedLines.Lake Lake, Dictionary<(int, int), GeneratedWater.Piece> Pieces)> World = new(() =>
    {
        var grid = ParallelRidgesTests.Solve(1);   // its own solve: Flood changes the lines
        var lines = grid.Lines!;
        var (dam, _) = lines.Narrowest(lines.River!, Rise);
        var lake = lines.Flood(dam, dam.Water + Rise);
        return (grid, lake, GeneratedWater.Build(grid));
    });

    /// <summary>Every river and creek vertex inside its edge lies the lip over its line's carved bed. A creek's falls to its
    /// river's at the mouth, or lifts to the ground at its middle. The flow's seconds never run back, and no ribbon quad folds
    /// over itself at a bend.</summary>
    [Fact]
    public void RibbonsLieOnTheWaterAndFlowDownstream()
    {
        var (grid, _, pieces) = World.Value;
        var lines = grid.Lines!;
        var t = grid.Profile.Lines;
        int folded = 0, quads = 0;
        foreach (var piece in pieces.Values)
        {
            // Every ninth vertex: the nearest-line search is the slow part.
            foreach (var v in piece.Vertices.Where((v, i) => i % 9 == 0 && v.Look.A < 0.75f && v.Depth.Y > 0f))
            {
                var near = lines.Nearest(v.Position.X, v.Position.Z, 400f);
                Assert.True(near is { } n && OnBed(n, v.Position), $"water at {v.Position} is off its line");
            }
            for (int k = 0; k < piece.Indices.Count; k += 6)
            {
                var a = piece.Vertices[piece.Indices[k]];
                if (a.Look.A > 0.75f)
                    continue;
                var (b, c) = (piece.Vertices[piece.Indices[k + 1]], piece.Vertices[piece.Indices[k + 2]]);
                quads++;
                // Rows run downstream: the second row's seconds are later, and its corner on the same column.
                Assert.True(b.Uv.X >= a.Uv.X, $"flow runs back at {a.Position}");
                float area = new Vector2(b.Position.X - a.Position.X, b.Position.Z - a.Position.Z).Cross(new Vector2(c.Position.X - a.Position.X, c.Position.Z - a.Position.Z));
                float expect = new Vector2(a.Flow.X, a.Flow.Z).Cross(new Vector2(-a.Flow.Z, a.Flow.X));
                folded += Math.Sign(area) != Math.Sign(expect) && MathF.Abs(area) > 1f ? 1 : 0;
            }
        }
        Assert.True(quads > 1000, $"{quads} ribbon quads");
        Assert.True(folded <= quads / 500, $"{folded} of {quads} ribbon quads fold over");

        bool OnBed(GeneratedLines.Nearby n, Vector3 at)
        {
            bool creek = n.Line.Kind == GeneratedLines.LineKind.Creek;
            float drawn = n.Point.Water - (creek ? t.CreekDepth : t.Depth) + GeneratedWater.Lip;
            return MathF.Abs(drawn - at.Y) < 1.5f
                || (creek && at.Y > drawn - (t.Depth - t.CreekDepth) - 0.1f && at.Y < Math.Max(grid.HeightAt(n.Point.At.X, n.Point.At.Y), grid.HeightAt(at.X, at.Z)) + 3f);
        }
    }

    /// <summary>The river's water lies on the ground it was carved into, so a low pass sees no gap under its edge. It does so
    /// out to the map's edge. In the border block the carve folds, and the water follows it on to its mirror.</summary>
    [Fact]
    public void RiverWaterLiesOnItsBedToTheMapEdge()
    {
        var (grid, _, pieces) = World.Value;
        var wet = pieces.Values.SelectMany(p => p.Vertices).Where(v => v.Look.A == 0f && v.Depth.Y > 0f).ToList();
        float Over(GeneratedWater.Vertex v) => v.Position.Y - grid.HeightAt(v.Position.X, v.Position.Z);
        Assert.True(wet.Count > 1000);
        Assert.True(wet.Max(Over) < 1.2f, $"water stands {wet.Max(Over):0.0} m over the ground");
        Assert.True(wet.Count(v => Over(v) < -0.5f) <= wet.Count / 1000, $"{wet.Count(v => Over(v) < -0.5f)} water vertices lie under the ground");
        float reach = wet.Max(v => Math.Max(MathF.Abs(v.Position.X - grid.Centre.X), MathF.Abs(v.Position.Z - grid.Centre.Y)));
        Assert.True(reach > grid.HalfExtent - 64f, $"the river's water ends {grid.HalfExtent - reach:0} m short of the map's edge");
    }

    /// <summary>A creek's water reaches its stem's with no dry strip between them. The river's drawn bank wanders in
    /// from its line's edge and carries gravel bars.</summary>
    [Fact]
    public void NoDryStripLiesAcrossACreeksMouth()
    {
        var grid = ParallelRidgesTests.SeedOne.Value;   // without the lake, which drowns most mouths
        var (lines, pieces) = (grid.Lines!, GeneratedWater.Build(grid));
        int mouths = 0;
        var dry = new List<string>();
        foreach (var creek in lines.All.Where(l => l.Into >= 0))
        {
            var (stem, mouth) = (lines.All[creek.Into], creek.Points[^1].At);
            var last = creek.Points.Where(p => creek.Points[^1].Along - p.Along < 130f).ToList();
            if (last.Any(p => lines.InBorder(p.At.X - grid.Centre.X) || lines.InBorder(p.At.Y - grid.Centre.Y)))
            {
                continue;
            }
            mouths++;
            var near = pieces.Values.SelectMany(p => Enumerable.Range(0, p.Indices.Count / 3).Select(k => (A: p.Vertices[p.Indices[3 * k]], B: p.Vertices[p.Indices[(3 * k) + 1]], C: p.Vertices[p.Indices[(3 * k) + 2]])))
                .Where(q => new Vector2(q.A.Position.X, q.A.Position.Z).DistanceTo(mouth) < 160f).ToList();
            for (int k = 0; k < 8 * (last.Count - 1); k++)
            {
                var at = last[k / 8].At.Lerp(last[(k / 8) + 1].At, k % 8 / 8f);
                // A creek reads as deep from its edge on, the river from about a metre.
                if (!near.Any(q => Depth(q.A, q.B, q.C, at) > (q.A.Look.A > 0.25f ? 0.1f : 0.8f)))
                {
                    dry.Add(FormattableString.Invariant($"creek {creek.Id} at {at}, {lines.DistanceTo(stem, at.X, at.Y):0} m from the middle of line {stem.Id}"));
                }
            }
        }
        Assert.True(mouths >= 4, $"only {mouths} mouths");
        Assert.True(dry.Count == 0, $"{dry.Count} dry places: {string.Join("; ", dry.Take(12))}");

        // The depth a triangle draws at a point, or a dry one where it does not cover it.
        static float Depth(GeneratedWater.Vertex a, GeneratedWater.Vertex b, GeneratedWater.Vertex c, Vector2 at)
        {
            Vector2 F(GeneratedWater.Vertex v) => new(v.Position.X, v.Position.Z);
            float whole = (F(b) - F(a)).Cross(F(c) - F(a));
            if (MathF.Abs(whole) < 1e-3f)
            {
                return -9f;
            }
            float u = (at - F(a)).Cross(F(c) - F(a)) / whole, w = (F(b) - F(a)).Cross(at - F(a)) / whole;
            return u < -1e-3f || w < -1e-3f || u + w > 1.001f ? -9f : a.Depth.X + (u * (b.Depth.X - a.Depth.X)) + (w * (c.Depth.X - a.Depth.X));
        }
    }

    /// <summary>The white water stands in each gap's rapid, which falls on the gap's downstream flank. It is seldom in a
    /// pool far from the gaps, where a riffle steps a metre.</summary>
    [Fact]
    public void RapidsFoamInTheGapsOnly()
    {
        var (grid, _, pieces) = World.Value;
        var lines = grid.Lines!;
        var river = pieces.Values.SelectMany(p => p.Vertices).Where(v => v.Look.A == 0f).ToList();
        foreach (var gap in lines.Gaps)
        {
            var at = river.Where(v => new Vector2(v.Position.X, v.Position.Z).DistanceTo(gap.At) < 1600f).ToList();
            if (at.Count > 0)
                Assert.True(at.Max(v => v.Look.R) > 0.6f, $"gap at {gap.At} has no rapid");
        }
        var far = river.Where(v => lines.Gaps.All(g => new Vector2(v.Position.X, v.Position.Z).DistanceTo(g.At) > 2500f)).ToList();
        Assert.True(far.Count > 100);
        Assert.True(far.Count(v => v.Look.R > 0.6f) < far.Count / 20, "a pool far from the gaps foams");
    }

    /// <summary>The lake holds only ground under its level, the river below the dam keeps its own water, and no ribbon
    /// lies under the lake's sheet.</summary>
    [Fact]
    public void LakeFloodsBehindTheDamOnly()
    {
        var (grid, lake, pieces) = World.Value;
        var lines = grid.Lines!;
        var river = lines.River!;
        Assert.True(lake.Wet.Count(w => w) > 50, "the lake floods nothing");
        float x0 = grid.Centre.X - grid.HalfExtent, z0 = grid.Centre.Y - grid.HalfExtent;
        for (int j = 0; j < lake.Rows; j++)
        {
            for (int i = 0; i < lake.Cols; i++)
            {
                if (lake.Wet[(j * lake.Cols) + i])
                    Assert.True(grid.HeightAt(x0 + ((i + lake.I0) * grid.Spacing), z0 + ((j + lake.J0) * grid.Spacing)) < lake.Level);
            }
        }
        var above = GeneratedLines.At(river, lake.Dam.Along - 300f).At;
        var below = GeneratedLines.At(river, lake.Dam.Along + 300f);
        Assert.Equal(lake.Level, lines.WaterAt(above.X, above.Y));
        Assert.Equal(below.Water, lines.WaterAt(below.At.X, below.At.Y));
        foreach (var v in pieces.Values.SelectMany(p => p.Vertices).Where(v => v.Look.A < 0.75f && v.Depth.Y > 0f))
        {
            // The dam stands over the ribbon's last row under its line.
            if (lines.LakeAt(v.Position.X, v.Position.Z) is { } held && new Vector2(v.Position.X, v.Position.Z).DistanceTo(lake.Dam.At) > 80f)
                Assert.True(v.Position.Y >= held.Level - 2f, $"a ribbon at {v.Position} lies under the lake");
        }
        // Water colliders over the lake and the lines.
        Assert.True(pieces.Values.Sum(p => p.Collider().Length) > 3000);
    }
}
