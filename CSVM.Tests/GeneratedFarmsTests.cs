using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>Valley farms and their fields (<see cref="GeneratedFarms"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedFarmsTests
{
    private static readonly Lazy<GeneratedWorld.Grid> One = ParallelRidgesTests.SeedOne;

    private readonly ITestOutputHelper _out;

    public GeneratedFarmsTests(ITestOutputHelper output) => _out = output;

    /// <summary>Seed 1's fields, hedges, lanes and yards lie off every line, the water, rock, pads, towns and slopes. No tree
    /// stands in them but on a hedge, and each farmstead stands whole in its yard.</summary>
    [Fact]
    public void FieldsKeepOffLinesWaterSlopesAndForest() => Check(One.Value, _out, 8f);

    /// <summary>Seed 1 farms its open valley floor wall to wall: most of the floor a field could take is in one. Its blocks
    /// abut along the floor, and its farmsteads stand a few hundred metres apart, not one a block.</summary>
    [Fact]
    public void TheOpenFloorIsFarmedContinuously()
    {
        var g = One.Value;
        var (share, farmed) = FloorShare(g);
        _out.WriteLine($"seed 1: {share:P0} of the open floor in fields, {farmed:P0} farmed");
        Assert.True(share >= 0.5f, $"{share:P0} of the open floor in fields");
        int farmsteads = g.Farms.Count(f => f.Yard != null);
        Assert.InRange(farmsteads, 4, g.Profile.Farms.FarmsMax);
        Assert.True(g.Farms.Count >= 2 * farmsteads, $"{g.Farms.Count} blocks for {farmsteads} farmsteads");
        Assert.Contains(g.Farms.SelectMany(f => f.Plots), p => p.Crop == GeneratedFarms.Crop.Hedge);
    }

    /// <summary>A field's kind comes by the profile's field shares, pasture by the farms' own; every kind it names grows.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void FieldsGrowTheProfilesKinds()
    {
        var kinds = One.Value.Farms.SelectMany(f => f.Fields).GroupBy(p => p.Crop).ToDictionary(k => k.Key, k => k.Count());
        _out.WriteLine(string.Join(" ", kinds.Select(k => $"{k.Key}x{k.Value}")));
        foreach (var crop in new[] { GeneratedFarms.Crop.Pasture, GeneratedFarms.Crop.Corn, GeneratedFarms.Crop.Hay, GeneratedFarms.Crop.WheatRipe, GeneratedFarms.Crop.Fallow })
            Assert.True(kinds.ContainsKey(crop), $"no {crop}");
    }

    /// <summary>A plot's sides cut the ground it lies on: inside reads in, outside reads out, whatever the quads.</summary>
    [Fact]
    public void APlotHoldsWhatItsSidesEnclose()
    {
        var plot = GeneratedFarms.Plot.Of(new[] { new Vector2(0f, 0f), new Vector2(0f, 100f), new Vector2(40f, 110f), new Vector2(40f, 0f) },
            GeneratedFarms.Crop.Hay, Colors.White, Vector2.Down);
        Assert.True(plot.Holds(20f, 50f));
        Assert.True(plot.Holds(39f, 105f));
        Assert.False(plot.Holds(1f, 105f));
        Assert.False(plot.Holds(-1f, 50f));
        Assert.All(Enumerable.Range(0, 4), k => Assert.True(plot.Inside(k, 20f, 50f) > 0f));
        Assert.Equal(20f, plot.Depth(20f, 50f), 3);
        Assert.Equal(-1f, plot.Depth(-1f, 50f), 3);
    }

    /// <summary>The desert, the islands and the Plains lay none.</summary>
    [Fact]
    public void OtherBiomesLayNone()
    {
        foreach (string biome in new[] { "desert", "islands", "plains" })
            Assert.Equal(0, BiomeProfile.Named(biome)!.Farms.FarmsMax);
        Assert.Empty(GeneratedWorld.Solve(TileSolverTests.Desert, 1)!.Farms);
    }

    /// <summary>Seeds 1 to 40 hold the checks, sampled more coarsely, and each lays farmsteads within the profile's bound. A
    /// second solve of two of them lays the same farms. Seeds 1 to 5 report their open floor's farmed share.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void FarmsHoldOverSeeds()
    {
        var counts = new List<int>();
        var fields = new List<int>();
        foreach (int seed in Enumerable.Range(1, 40))
        {
            var g = ParallelRidgesTests.Solve(seed);
            Check(g, _out, 24f);
            counts.Add(g.Farms.Count(f => f.Yard != null));
            fields.Add(g.Farms.Sum(f => f.Fields.Count()));
            if (seed <= 5)
            {
                var (share, farmed) = FloorShare(g);
                _out.WriteLine($"seed {seed}: {share:P0} of the open floor in fields, {farmed:P0} farmed");
            }
            if (seed <= 2)
            {
                var again = ParallelRidgesTests.Solve(seed);
                Assert.Equal(g.Farms.SelectMany(f => f.Models), again.Farms.SelectMany(f => f.Models));
                Assert.Equal(g.Farms.SelectMany(f => f.Plots).SelectMany(p => p.Corners), again.Farms.SelectMany(f => f.Plots).SelectMany(p => p.Corners));
            }
        }
        _out.WriteLine($"farmsteads per seed: {string.Join(", ", counts)}");
        _out.WriteLine($"fields per seed: {string.Join(", ", fields)}");
        Assert.All(counts, c => Assert.InRange(c, 1, ParallelRidgesTests.Profile.Farms.FarmsMax));
    }

    // The share of the open valley floor in fields, and in any plot, sampled every 32 m. Open floor lies off water, beds,
    // rock, pads and towns, and the line keep off a line or the rail. It is no steeper than a field may lie, outside the
    // woodlots and within the floor rise of the nearest floor point. The same reading serves every round of the layout.
    internal static (float Fields, float Farmed) FloorShare(GeneratedWorld.Grid g)
    {
        var t = g.Profile.Farms;
        var lines = g.Lines!;
        var floor = g.ValleyLines.SelectMany(v => v.Floor).ToList();
        var cells = floor.GroupBy(p => ((int)MathF.Floor(p.X / 512f), (int)MathF.Floor(p.Z / 512f))).ToDictionary(k => k.Key, k => k.ToArray());
        float inner = g.HalfExtent - g.BorderMetres - GeneratedWorld.MeshMetres;
        int open = 0, fields = 0, farmed = 0;
        for (float z = g.Centre.Y - inner; z < g.Centre.Y + inner; z += 32f)
        {
            for (float x = g.Centre.X - inner; x < g.Centre.X + inner; x += 32f)
            {
                int cx = (int)MathF.Floor(x / 512f), cz = (int)MathF.Floor(z / 512f);
                Vector3? near = null;
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        foreach (var p in cells.TryGetValue((cx + dx, cz + dz), out var c) ? c : Array.Empty<Vector3>())
                        {
                            if (near == null || new Vector2(p.X - x, p.Z - z).LengthSquared() < new Vector2(near.Value.X - x, near.Value.Z - z).LengthSquared())
                                near = p;
                        }
                    }
                }
                if (near is not { } n || g.HeightAt(x, z) - n.Y > t.FloorAbove || g.WaterAt(x, z) || lines.OnBed(x, z)
                    || (lines.Nearest(x, z, lines.Reach) is { } l && l.Distance - (0.5f * l.Point.Width) < t.LineKeep)
                    || lines.Rail?.Nearest(x, z, lines.Rail.HalfWidth + t.LineKeep) != null || g.PadAt(x, z)
                    || (g.Face?.RockAt(x, z) ?? g.RockAt(x, z)) || g.CoalTowns.Any(town => town.Distance(new Vector2(x, z)) < t.TownKeep)
                    || ForestCover.Woodlot(g.Profile.Forest, (uint)g.Seed, x, z) > 0.5f)
                    continue;
                float sx = g.HeightAt(x + 8f, z) - g.HeightAt(x - 8f, z), sz = g.HeightAt(x, z + 8f) - g.HeightAt(x, z - 8f);
                if (MathF.Sqrt((sx * sx) + (sz * sz)) / 16f > t.MaxSlope)
                    continue;
                open++;
                var plot = g.PlotAt(x, z);
                farmed += plot != null ? 1 : 0;
                fields += plot is { Field: true } ? 1 : 0;
            }
        }
        return (fields / (float)Math.Max(open, 1), farmed / (float)Math.Max(open, 1));
    }

    private static void Check(GeneratedWorld.Grid g, ITestOutputHelper output, float step)
    {
        var t = g.Profile.Farms;
        var lines = g.Lines!;
        var forest = ForestCover.Of(g)!;
        Assert.NotEmpty(g.Farms);
        // The camps' ground joins the farms', but GeneratedCampsTests holds it: a camp's track may ford a stream.
        var camp = g.Camps.SelectMany(c => c.Plots).ToHashSet(ReferenceEqualityComparer.Instance);
        var plots = g.Farms.SelectMany(f => f.Plots).Where(p => !camp.Contains(p)).ToList();
        var fields = plots.Where(p => p.Field).ToList();
        float area = 0f;
        foreach (var farm in g.Farms.Where(f => f.Yard != null))
        {
            Assert.Equal(GeneratedModels.Complexes["farmstead"].Length, farm.Models.Count);
            foreach (var m in farm.Models)
            {
                var at = new Vector2(m.Position.X, m.Position.Z);
                Assert.Equal(g.HeightAt(at.X, at.Y), m.Position.Y);
                Assert.True(g.PlotAt(at.X, at.Y) is null or { Crop: GeneratedFarms.Crop.Yard }, $"{m.Name} at ({at.X:0},{at.Y:0}) stands in a field");
                Assert.False(g.WaterAt(at.X, at.Y) || lines.OnBed(at.X, at.Y), $"{m.Name} at ({at.X:0},{at.Y:0}) stands off the water");
            }
        }
        Assert.All(g.Farms.Where(f => f.Yard == null), f => Assert.Empty(f.Models));
        foreach (var plot in plots)
        {
            var c = plot.Corners;
            area += plot.Field ? Area(c) : 0f;
            // A field overlaps no other plot; lanes meet and cross one another.
            if (plot.Field)
                Assert.Single(plots, o => o.Holds(plot.Middle.X, plot.Middle.Y));
            // A road piece square over the rail, its middle on the rail's bed, is a level crossing: it may lie on that bed.
            bool crossing = plot.Road is { } road && lines.Rail is { } rail && rail.OnBed(plot.Middle.X, plot.Middle.Y)
                && rail.Nearest(plot.Middle.X, plot.Middle.Y, 30f) is { } r && MathF.Abs(road.Dir.Dot(r.Point.Direction)) < 0.1f;
            foreach (var p in Samples(plot, step))
            {
                string where = $"seed {g.Seed} {plot.Crop} at ({p.X:0},{p.Y:0})";
                Assert.False(g.WaterAt(p.X, p.Y) || lines.OnLineBed(p.X, p.Y) || (lines.Rail?.OnBed(p.X, p.Y) == true && !crossing), $"{where} lies on water or a bed");
                Assert.False(g.Face?.RockAt(p.X, p.Y) ?? g.RockAt(p.X, p.Y), $"{where} lies on rock");
                Assert.False(g.PadAt(p.X, p.Y), $"{where} lies on a pad");
                Assert.False(g.CoalTowns.Any(town => town.Distance(p) < 1f), $"{where} lies in a coal town");
                if (plot.Crop != GeneratedFarms.Crop.Hedge)
                    Assert.Equal(0f, forest.DensityAt(p.X, p.Y));
                if (!plot.Field)
                    continue;
                Assert.Same(plot, g.PlotAt(p.X, p.Y));
                Assert.False(lines.Nearest(p.X, p.Y, lines.Reach) is { } n && n.Distance - (0.5f * n.Point.Width) < t.LineKeep - 1f, $"{where} lies near a line");
                Assert.True(lines.Rail?.Nearest(p.X, p.Y, lines.Rail.HalfWidth + t.LineKeep - 1f) == null, $"{where} lies near the rail");
                float dx = g.HeightAt(p.X + 8f, p.Y) - g.HeightAt(p.X - 8f, p.Y), dz = g.HeightAt(p.X, p.Y + 8f) - g.HeightAt(p.X, p.Y - 8f);
                Assert.True(MathF.Sqrt((dx * dx) + (dz * dz)) / 16f <= t.MaxSlope + 0.02f, $"{where} lies on a slope");
            }
        }
        // A lane keeps off the fields: none holds a point of a lane piece 0.7 m or more inside its edges.
        foreach (var piece in plots.Select(p => p.Road).OfType<GeneratedRoads.Piece>())
        {
            foreach (var f in new[] { 0.1f, 0.5f, 0.9f })
            {
                foreach (var q in new[] { -0.8f, 0f, 0.8f })
                {
                    var p = piece.A.Lerp(piece.B, f) + (piece.SideA.Lerp(piece.SideB, f) * q);
                    var on = g.PlotsOn((int)MathF.Floor((p.X - g.Centre.X + g.HalfExtent) / GeneratedWorld.MeshMetres), (int)MathF.Floor((p.Y - g.Centre.Y + g.HalfExtent) / GeneratedWorld.MeshMetres));
                    Assert.False(on?.Any(o => o.Field && o.Holds(p.X, p.Y)) ?? false, $"seed {g.Seed} a lane at ({p.X:0},{p.Y:0}) lies in a field");
                }
            }
        }
        output.WriteLine($"seed {g.Seed}: {g.Farms.Count} blocks, {g.Farms.Count(f => f.Yard != null)} farmsteads, {fields.Count} fields "
            + $"({string.Join(" ", plots.GroupBy(p => p.Crop).Select(k => $"{k.Key}x{k.Count()}"))}), {area / 1e6f:0.00} km2");
    }

    // Points inside a plot every `step` metres, and each corner pulled half a metre in.
    private static IEnumerable<Vector2> Samples(GeneratedFarms.Plot plot, float step)
    {
        var b = plot.Bounds;
        foreach (var c in plot.Corners)
            yield return c + ((plot.Middle - c).Normalized() * 0.5f);
        for (float z = b.Position.Y + (step / 2f); z < b.End.Y; z += step)
        {
            for (float x = b.Position.X + (step / 2f); x < b.End.X; x += step)
            {
                if (plot.Depth(x, z) > 0.5f)
                    yield return new Vector2(x, z);
            }
        }
    }

    private static float Area(Vector2[] c) => 0.5f * MathF.Abs(Enumerable.Range(0, c.Length).Sum(k => c[k].Cross(c[(k + 1) % c.Length])));
}
