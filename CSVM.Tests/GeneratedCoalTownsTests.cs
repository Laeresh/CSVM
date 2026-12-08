using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>Coal towns at the rail's sidings (<see cref="GeneratedCoalTowns"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedCoalTownsTests
{
    private static readonly Lazy<GeneratedWorld.Grid> One = new(() => ParallelRidgesTests.Solve(1));

    private readonly ITestOutputHelper _out;

    public GeneratedCoalTownsTests(ITestOutputHelper output) => _out = output;

    /// <summary>Seed 1's towns stand at sidings, every model on its ground and clear of the rail, the water, rock and each
    /// other. Every heap keeps off the track and the houses, raised into the ground in coal waste. The forest keeps off.</summary>
    [Fact]
    public void TownsStandOnTheirGroundAtSidings() => Check(One.Value, _out);

    /// <summary>The desert, the islands and the Plains lay none.</summary>
    [Fact]
    public void OtherBiomesLayNone()
    {
        foreach (string biome in new[] { "desert", "islands", "plains" })
            Assert.Equal(0, BiomeProfile.Named(biome)!.CoalTowns.TownsMax);
        Assert.Empty(GeneratedWorld.Solve(TileSolverTests.Desert, 1)!.CoalTowns);
    }

    /// <summary>Seeds 1 to 8 hold the checks and the count keeps within the profile's bounds. A second solve of two of them
    /// lays the same towns.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TownsHoldOverSeeds()
    {
        var counts = new List<int>();
        foreach (int seed in Enumerable.Range(1, 8))
        {
            var g = ParallelRidgesTests.Solve(seed);
            Check(g, _out);
            counts.Add(g.CoalTowns.Count);
            if (seed <= 2)
            {
                var again = ParallelRidgesTests.Solve(seed);
                Assert.Equal(g.CoalTowns.SelectMany(t => t.Models), again.CoalTowns.SelectMany(t => t.Models));
                Assert.Equal(g.CoalTowns.SelectMany(t => t.Heaps), again.CoalTowns.SelectMany(t => t.Heaps));
            }
        }
        _out.WriteLine($"towns per seed: {string.Join(", ", counts)}");
        Assert.All(counts, c => Assert.InRange(c, 1, ParallelRidgesTests.Profile.CoalTowns.TownsMax));
        Assert.True(counts.Average() >= ParallelRidgesTests.Profile.CoalTowns.TownsMin, $"towns per seed {string.Join(", ", counts)}");
    }

    private static void Check(GeneratedWorld.Grid g, ITestOutputHelper output)
    {
        var t = g.Profile.CoalTowns;
        var rail = g.Lines!.Rail!;
        Assert.InRange(g.CoalTowns.Count, 1, Math.Min(t.TownsMax, rail.Sidings.Count));
        var forest = ForestCover.Of(g)!;
        foreach (var town in g.CoalTowns)
        {
            var siding = rail.Sidings[town.Siding];
            Assert.Equal(new Vector2(siding.Middle.X, siding.Middle.Z), town.Origin);
            Assert.InRange(MathF.Abs(Mathf.Wrap(town.Heading - siding.Heading, -180f, 180f)), 0f, 0.01f);
            var names = town.Models.Select(m => GeneratedModels.BaseOf(m.Name)).ToList();
            foreach (string part in new[] { "tipple", "headframe", "powerhouse", "depot", "company_house", "hopper_loaded" })
                Assert.Contains(part, names);
            Assert.InRange(town.Heaps.Count, 1, t.HeapsMax);
            output.WriteLine($"seed {g.Seed} town at siding {town.Siding} ({town.Origin.X:0},{town.Origin.Y:0}): {string.Join(" ", names.GroupBy(n => n).Select(n => $"{n.Key}x{n.Count()}"))}; heaps {string.Join(" ", town.Heaps.Select(h => $"r{h.Radius:0}/h{h.Height:0}/l{h.A.DistanceTo(h.B):0}"))}");

            // Each building's footprint: its lowest point on the ground, its highest buried no more than the rise allows.
            var boxes = new List<(string Name, Rect2 Box)>();
            foreach (var m in town.Models)
            {
                string name = GeneratedModels.BaseOf(m.Name);
                Assert.True(m.Origin, $"{name} stands by its origin");
                if (name is "hopper_loaded" or "hopper_empty" or "locomotive")
                {
                    Assert.Equal(siding.Middle.Y, m.Position.Y);
                    Assert.InRange(MathF.Abs((new Vector2(m.Position.X, m.Position.Z) - town.Origin).Dot(town.Up)), 0f, 0.01f);
                    continue;
                }
                var box = Box(town, m);
                boxes.Add((name, box));
                if (name == "tipple")
                {
                    Assert.Equal(siding.Middle.Y, m.Position.Y);
                    continue;
                }
                var points = Grid(town, box).ToList();
                float lo = points.Min(p => g.HeightAt(p.X, p.Y)), hi = points.Max(p => g.HeightAt(p.X, p.Y));
                Assert.InRange(m.Position.Y - lo, -0.05f, 0.01f);
                Assert.True(hi - m.Position.Y <= (name is "headframe" or "powerhouse" or "vent_house" or "mine_portal" ? t.WorksRise : t.Rise) + 0.01f,
                    $"seed {g.Seed}: {name} at {m.Position} buried {hi - m.Position.Y:0.0} m");
                foreach (var p in points)
                {
                    Assert.False(g.Lines.OnBed(p.X, p.Y), $"seed {g.Seed}: {name} on a bed at {p}");
                    Assert.Null(rail.Nearest(p.X, p.Y, 8f));
                    Assert.False(g.WaterAt(p.X, p.Y));
                    Assert.False(g.Face?.RockAt(p.X, p.Y) ?? g.RockAt(p.X, p.Y), $"seed {g.Seed}: {name} on rock at {p}");
                    Assert.False(g.PadAt(p.X, p.Y));
                    Assert.True(forest.DensityAt(p.X, p.Y) <= 0f, $"seed {g.Seed}: forest on the {name} at {p}");
                }
            }
            for (int i = 0; i < boxes.Count; i++)
            {
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    // The mine's own parts meet, as the generator's complex lays them: the tipple's gallery reaches the headframe.
                    bool mine = new[] { boxes[i].Name, boxes[j].Name }.All(n => n is "tipple" or "headframe" or "powerhouse");
                    Assert.False(!mine && boxes[i].Box.Intersects(boxes[j].Box), $"seed {g.Seed}: {boxes[i].Name} overlaps {boxes[j].Name}");
                }
            }

            // The heaps: off the rail by its graded strip, off the water, a mesh quad's diagonal off every building, raised and
            // drawn in coal waste.
            foreach (var h in town.Heaps)
            {
                var top = 0.5f * (h.A + h.B);
                var reach = new Rect2(h.A, Vector2.Zero).Expand(h.B).Grow(h.Radius);
                for (float x = reach.Position.X; x <= reach.End.X; x += 8f)
                {
                    for (float z = reach.Position.Y; z <= reach.End.Y; z += 8f)
                    {
                        if (GeneratedCoalTowns.Heap.ToSegment(new Vector2(x, z), h.A, h.B) <= h.Radius)
                            Assert.Null(rail.Nearest(x, z, 100f));
                    }
                }
                foreach (var (name, box) in boxes)
                {
                    foreach (var p in Grid(town, box))
                        Assert.True(GeneratedCoalTowns.Heap.ToSegment(p, h.A, h.B) >= h.Radius + 90f, $"seed {g.Seed}: a heap within a quad of the {name}");
                }
                // The top over the ground 20 m past the foot either side of it.
                var across = (h.A == h.B ? Vector2.Right : (h.B - h.A).Normalized()).Orthogonal();
                float H(Vector2 p) => g.HeightAt(p.X, p.Y);
                float rise = H(top) - (0.5f * (H(top + (across * (h.Radius + 20f))) + H(top - (across * (h.Radius + 20f)))));
                Assert.True(rise > 0.75f * h.Height, $"seed {g.Seed}: the heap at {top} stands {rise:0.0} m");
                // Its flanks fall at a tip's slope from the top to half its radius out, the ground's own lean cancelled across.
                float drop = H(top) - (0.5f * (H(top + (across * 0.5f * h.Radius)) + H(top - (across * 0.5f * h.Radius))));
                float degrees = Mathf.RadToDeg(MathF.Atan(drop / (0.5f * h.Radius)));
                Assert.True(degrees is > 28f and < 38f, $"seed {g.Seed}: the heap at {top} falls at {degrees:0.0} degrees");
                // Its quads are cut and kept clear, so no tree stands on it.
                var q = (top - new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent)) / GeneratedWorld.MeshMetres;
                Assert.True(g.HeapsOn((int)MathF.Floor(q.X), (int)MathF.Floor(q.Y)) != null && g.YardAt((int)MathF.Floor(q.X), (int)MathF.Floor(q.Y)),
                    $"seed {g.Seed}: the heap at {top} is not cut");
                Assert.True(forest.DensityAt(top.X, top.Y) <= 0f);
            }
            var smoke = 0.5f * (town.Heaps[0].A + town.Heaps[0].B);
            Assert.Equal(new Vector2(smoke.X, smoke.Y), new Vector2(town.Smoke.X, town.Smoke.Z));
        }
    }

    // A placed model's footprint in its town's frame.
    private static Rect2 Box(GeneratedCoalTowns.Town town, GeneratedWorld.PlacedObject m)
    {
        var b = GeneratedCoalTowns.BoxOf(m.Name);
        var q = new Vector2(m.Position.X, m.Position.Z) - town.Origin;
        float u = q.Dot(town.Along), v = q.Dot(town.Up);
        // The front (+z) faces down the frame's v; +x runs along u or against it.
        var x = new Vector2(MathF.Cos(Mathf.DegToRad(m.Heading)), MathF.Sin(Mathf.DegToRad(m.Heading)));
        float o = MathF.Sign(x.Dot(town.Along));
        float u0 = o > 0 ? u + b.X0 : u - b.X1;
        return new Rect2(u0, v - b.Z1, b.X1 - b.X0, b.Z1 - b.Z0);
    }

    // World points every 4 m or less over a footprint.
    private static IEnumerable<Vector2> Grid(GeneratedCoalTowns.Town town, Rect2 box)
    {
        int nu = (int)MathF.Ceiling(box.Size.X / 4f), nv = (int)MathF.Ceiling(box.Size.Y / 4f);
        for (int j = 0; j <= nv; j++)
        {
            for (int i = 0; i <= nu; i++)
                yield return town.Origin + (town.Along * (box.Position.X + (box.Size.X * i / nu))) + (town.Up * (box.Position.Y + (box.Size.Y * j / nv)));
        }
    }
}
