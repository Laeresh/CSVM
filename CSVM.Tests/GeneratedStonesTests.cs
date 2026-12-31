using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Vegetation;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The generated desert's stones and density noise (<see cref="GeneratedStones"/>,
/// <see cref="GeneratedWorld.DensityMask"/>, <see cref="GeneratedWorld.Vegetation"/>) on the shipped
/// desert's solve and on hand-made entries. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedStonesTests
{
    private static readonly Lazy<GeneratedWorld.Grid> Desert = new(() => GeneratedWorld.Solve(TileSolverTests.Desert, 1)!);

    /// <summary>The density factor is 0 on bare ground, 1 halfway, 2 at the densest, and never falls as the noise rises.</summary>
    [Fact]
    public void TheDensityFactorRunsFromBareToDense()
    {
        var d = TileSolverTests.DesertProfile.Density;
        Assert.Equal(0f, GeneratedWorld.DensityFactor(d, 0.3f));
        Assert.Equal(0f, GeneratedWorld.DensityFactor(d, 0.45f));
        Assert.Equal(1f, GeneratedWorld.DensityFactor(d, 0.55f), 4);
        Assert.Equal(2f, GeneratedWorld.DensityFactor(d, 0.65f), 4);
        Assert.Equal(2f, GeneratedWorld.DensityFactor(d, 0.9f));
        for (float n = 0.3f; n < 0.8f; n += 0.01f)
            Assert.True(GeneratedWorld.DensityFactor(d, n + 0.01f) >= GeneratedWorld.DensityFactor(d, n));
    }

    /// <summary>A quad's rate: none past the slope limit, rock's and scree's own, and open ground's scaled by density.</summary>
    [Fact]
    public void AQuadsRateFollowsItsGround()
    {
        var t = TileSolverTests.DesertProfile.Stones;
        Assert.Equal(0f, GeneratedStones.PerHectare(t, GeneratedWorld.Ground.Rock, false, t.MaxSlope + 0.01f, 1f));
        Assert.Equal(t.RockPerHa, GeneratedStones.PerHectare(t, GeneratedWorld.Ground.Rock, false, 0.1f, 0f));
        Assert.Equal(t.ScreePerHa, GeneratedStones.PerHectare(t, GeneratedWorld.Ground.Sand, true, 0.1f, 0f));
        Assert.Equal(0f, GeneratedStones.PerHectare(t, GeneratedWorld.Ground.Sand, false, 0f, 0f));
        Assert.Equal(2f * t.ScrubPerHa, GeneratedStones.PerHectare(t, GeneratedWorld.Ground.Scrub, false, 0f, 2f));
        Assert.Equal(0f, GeneratedStones.PerHectare(t, GeneratedWorld.Ground.Water, true, 0f, 2f));
        Assert.Equal(0f, GeneratedStones.PerHectare(t, GeneratedWorld.Ground.Beach, true, 0f, 2f));
        Assert.True(t.ScreePerHa > t.RockPerHa && t.RockPerHa > t.ScrubPerHa && t.ScrubPerHa > t.SandPerHa);
    }

    /// <summary>On the shipped desert every stone stands on its quad's ground, never on a bare open quad or a steep
    /// one, within its kind's sizes. Scree lies beside rock and crowds its quads far more than open ground does.
    /// The placement repeats exactly.</summary>
    [Fact]
    public void TheDesertsStonesKeepTheirRules()
    {
        var grid = Desert.Value;
        var stones = GeneratedStones.Place(grid);
        float m = GeneratedWorld.MeshMetres, x0 = GeneratedWorld.Centre.X - grid.HalfExtent, z0 = GeneratedWorld.Centre.Y - grid.HalfExtent;
        int stride = (int)(m / grid.Spacing);
        var perQuad = new Dictionary<(int, int), int>();
        Assert.True(stones.Count > 10000, $"only {stones.Count} stones");
        foreach (var s in stones)
        {
            int qx = (int)MathF.Floor((s.At.X - x0) / m), qz = (int)MathF.Floor((s.At.Z - z0) / m);
            perQuad[(qx, qz)] = perQuad.GetValueOrDefault((qx, qz)) + 1;
            var ground = grid.GroundAt(qx, qz);
            bool beside = Enumerable.Range(-1, 3).Any(dz => Enumerable.Range(-1, 3).Any(dx => grid.GroundAt(qx + dx, qz + dz) == GeneratedWorld.Ground.Rock));
            Assert.Equal(ground != GeneratedWorld.Ground.Rock && beside, s.Scree);
            if (ground != GeneratedWorld.Ground.Rock && !s.Scree)
                Assert.True(grid.Density(x0 + ((qx + 0.5f) * m), z0 + ((qz + 0.5f) * m)) > 0f, $"an open stone on bare ground at {s.At}");
            float h00 = grid.At(qx * stride, qz * stride), h10 = grid.At((qx + 1) * stride, qz * stride);
            float h01 = grid.At(qx * stride, (qz + 1) * stride), h11 = grid.At((qx + 1) * stride, (qz + 1) * stride);
            float slope = new Vector2(h10 + h11 - h00 - h01, h01 + h11 - h00 - h10).Length() / (2f * m);
            var t = grid.Profile.Stones;
            Assert.True(slope <= t.MaxSlope, $"a stone on a {slope:0.00} slope at {s.At}");
            Assert.InRange(s.Size, s.Scree ? t.ScreeMinM : t.OpenMinM, s.Scree ? t.ScreeMaxM : t.OpenMaxM);
            Assert.InRange(grid.HeightAt(s.At.X, s.At.Z) - s.At.Y, 0f, s.Size);
        }
        double Mean(bool scree) => stones.Where(s => s.Scree == scree).GroupBy(s => ((int)MathF.Floor((s.At.X - x0) / m), (int)MathF.Floor((s.At.Z - z0) / m))).Average(g => g.Count());
        Assert.True(Mean(true) > 3 * Mean(false), $"scree {Mean(true):0.0} a quad, open {Mean(false):0.0}");
        Assert.Equal(stones, GeneratedStones.Place(grid));
    }

    /// <summary>On a coastal desert no stone stands in the sea, at its edge or on the beach.</summary>
    [Fact]
    public void ACoastsStonesStayOutOfTheSea()
    {
        var grid = GeneratedWorld.Solve(TileSolverTests.Desert, 1, null, true)!;
        float m = GeneratedWorld.MeshMetres, x0 = GeneratedWorld.Centre.X - grid.HalfExtent, z0 = GeneratedWorld.Centre.Y - grid.HalfExtent;
        var stones = GeneratedStones.Place(grid);
        Assert.True(stones.Count > 10000, $"only {stones.Count} stones");
        Assert.All(stones, s =>
        {
            Assert.True(grid.HeightAt(s.At.X, s.At.Z) >= GeneratedWorld.DryAbove, $"a stone in the sea at {s.At}");
            Assert.NotEqual(GeneratedWorld.Ground.Beach, grid.GroundAt((int)MathF.Floor((s.At.X - x0) / m), (int)MathF.Floor((s.At.Z - z0) / m)));
        });
    }

    /// <summary>The density mask reads the density factor at its texel centres, to a byte.</summary>
    [Fact]
    public void TheDensityMaskIsTheNoise()
    {
        var grid = Desert.Value;
        var mask = GeneratedWorld.DensityMask(grid);
        float texel = (mask.MaxX - mask.MinX) / mask.Side;
        var rng = new Random(5);
        int bare = 0, dense = 0;
        for (int k = 0; k < 2000; k++)
        {
            float x = mask.MinX + ((rng.Next(mask.Side) + 0.5f) * texel), z = mask.MinZ + ((rng.Next(mask.Side) + 0.5f) * texel);
            // A base pad is a clearing (C15).
            float want = grid.PadAt(x, z) ? 0f : grid.Density(x, z);
            Assert.InRange(MathF.Abs(Math.Min(want, 255f / 128f) - mask.At(x, z)), 0f, 1.01f / 128f);
            bare += want == 0f ? 1 : 0;
            dense += want > 1.5f ? 1 : 0;
        }
        Assert.True(bare > 0 && dense > 0, $"bare {bare}, dense {dense}");
    }

    /// <summary>The desert's entry sets its sand at its own density and picks the same bushes onto scrub; every other set
    /// and pick stays. An entry whose sand has no pick comes back as it is.</summary>
    [Fact]
    public void TheDesertThickensItsScrub()
    {
        var bushes = new[] { "brush1.flt", "brush2.flt" };
        var entry = new VegetationEntry
        {
            Seed = 3,
            Kinds = bushes.Select(b => new VegetationKind(b)).ToList(),
            Sets = new[] { new VegetationSet("scrub", bushes, 2.9f), new VegetationSet("scrub128", bushes, 3f) },
            Picks = new[] { new TexturePick("terpat04.tif", "scrub"), new TexturePick("terpat04-128.tif", "scrub128") },
        };
        var desert = GeneratedWorld.Vegetation(TileSolverTests.DesertProfile, entry);

        Assert.Equal(3, desert.Seed);
        Assert.Equal(bushes, desert.SetFor("terpat04.tif")!.Models);
        Assert.Equal(bushes, desert.SetFor("terpat01.tif")!.Models);
        Assert.True(desert.SetFor("terpat01.tif")!.Density > desert.SetFor("terpat04.tif")!.Density);
        Assert.True(desert.SetFor("terpat04.tif")!.Density > 2.9f);
        Assert.Equal(3f, desert.SetFor("terpat04-128.tif")!.Density);
        Assert.Null(desert.SetFor("cliff01.tif"));
        Assert.Same(VegetationEntry.Empty, GeneratedWorld.Vegetation(TileSolverTests.DesertProfile, VegetationEntry.Empty));
    }
}
