using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>Coal towns at the rail's sidings (<see cref="GeneratedCoalTowns"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedCoalTownsTests
{
    private static readonly Lazy<GeneratedWorld.Grid> One = ParallelRidgesTests.SeedOne;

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

    /// <summary>Seed 1's coal waste edge overlay fades across its pieces, its patches round, all the way round each heap.
    /// An opaque piece drew one row of its picture as streaks. A degenerate first triangle turned u onto the climb's
    /// diagonal, which stretched it. The ring stopped where the heap's quads did. Release tier: a world costs about 7 s.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheWasteEdgeFadesAcrossItsPiecesAllRoundEachHeap()
    {
        var gz = GeneratedWorldTests.HandBuiltWorld(out _, out _, out _);
        GeneratedWorld.Apply(gz, 1, SeamTiles.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(BiomeProfile.Folder, "appalachia.json")), ParallelRidgesTests.Profile));
        var g = gz.Generated()!;
        var heaps = g.CoalTowns.SelectMany(t => t.Heaps).ToList();
        Assert.NotEmpty(heaps);
        int edge = gz.Materials.FindIndex(m => m.TextureName == "appalachia_culm_edge.tif"), waste = gz.Materials.FindIndex(m => m.TextureName == "appalachia_culm.tif");
        float Ring(Vector3 v) => heaps.Max(h => h.Ring(new Vector2(v.X, v.Z)));
        float stretched = 0f, opaque = 0f;
        int drawn = 0, bare = 0;
        // A far chunk's twin lays no overlay at all.
        foreach (var mesh in gz.Meshes.Where(m => m.Polygons.Any(p => p.OverlayPasses != null)))
        {
            foreach (var p in mesh.Polygons.Where(p => p.VertexIndices.Count >= 3))
            {
                var pass = p.OverlayPasses?.FirstOrDefault(o => o.MaterialIndex == edge);
                var corners = p.VertexIndices.Select(c => mesh.Vertices[c]).ToArray();
                // A piece reaching well inside a heap's fade carries the overlay.
                bare += pass == null && p.MaterialIndex != waste && corners.Max(Ring) > -12f ? 1 : 0;
                if (pass == null)
                    continue;
                for (int k = 1; k + 1 < corners.Length; k++)
                {
                    var w = new[] { corners[0], corners[k], corners[k + 1] };
                    var uv = new[] { pass.UvCoords![0], pass.UvCoords[k], pass.UvCoords[k + 1] };
                    float ax = w[1].X - w[0].X, az = w[1].Z - w[0].Z, bx = w[2].X - w[0].X, bz = w[2].Z - w[0].Z, det = (ax * bz) - (az * bx);
                    if (MathF.Abs(det) < 1e-3f)
                        continue;
                    // A track's piece over the works' waste takes the overlay whole, under its own; the heaps' ring holds none.
                    opaque += uv.All(q => q.Y >= 0.999f) && Ring(w[0]) > -2f * GeneratedWorld.YardEdgeMetres ? MathF.Abs(det) / 2f : 0f;
                    if (uv.All(q => q.Y <= 0.02f) || uv.All(q => q.Y >= 0.98f))
                        continue;
                    drawn++;
                    stretched += GeneratedWorldTests.EdgeStretch(w, uv) > 8f && MathF.Abs(det) > 2f ? MathF.Abs(det) / 2f : 0f;
                }
            }
        }
        _out.WriteLine($"{drawn} partly drawn triangles, {stretched:0} m2 stretched, {opaque:0} m2 opaque by a heap, {bare} bare pieces in a ring");
        Assert.True(drawn > 500, $"{drawn} partly drawn waste edge triangles");
        Assert.True(stretched < 50f, $"{stretched:0} square metres of waste edge stretched past 8 times");
        Assert.True(opaque < 5f, $"{opaque:0} square metres of waste edge drawn at one row by a heap");
        Assert.Equal(0, bare);
    }

    /// <summary>Each of seed 1's towns has a main street between its first two rows, joined to its road out and lined with lamps.
    /// No house stands among the works.</summary>
    [Fact]
    public void EveryTownHasAMainStreet() => Assert.Equal(One.Value.CoalTowns.Count, MainStreets(One.Value, _out));

    /// <summary>Seeds 1 to 20 hold the main street's rules, and most streets meet a road out. They are solved with no set piece:
    /// one town in forty takes a street before its first row or none, and a piece moves which.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void MainStreetsHoldOverTwentySeeds()
    {
        var tiles = MixedBiomes.Pieceless("appalachia");
        var counts = new (int Towns, int Joined)[21];
        System.Threading.Tasks.Parallel.ForEach(Enumerable.Range(1, 20), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
        {
            var g = GeneratedWorld.Solve(tiles, seed)!;
            counts[seed] = (g.CoalTowns.Count, MainStreets(g, _out));
        });
        _out.WriteLine($"{counts.Sum(c => c.Joined)} of {counts.Sum(c => c.Towns)} main streets meet a road out");
        Assert.True(counts.Sum(c => c.Joined) * 2 > counts.Sum(c => c.Towns));
    }

    // Each town's main street is laid as a road with no building on it. Lamps line its upper edge, at most LampGap apart.
    // The houses keep WorksKeep along from the works. Returns how many streets meet a road out's flared mouth.
    internal static int MainStreets(GeneratedWorld.Grid g, ITestOutputHelper output)
    {
        const float LampGap = 100f, WorksKeep = 40f;
        float w = 0.5f * g.Profile.Roads.Width;
        var lamps = GeneratedSettlements.Lamps(g);
        int joined = 0;
        foreach (var town in g.CoalTowns)
        {
            string at = $"seed {g.Seed} coal town at ({town.Origin.X:0},{town.Origin.Y:0})";
            Vector2 World(Vector2 f) => town.Origin + (town.Along * f.X) + (town.Up * f.Y);
            Vector2 Frame(Vector2 p) => new((p - town.Origin).Dot(town.Along), (p - town.Origin).Dot(town.Up));
            float Off(Vector2 f) => Enumerable.Range(0, town.Street.Count - 1).Min(i => GeneratedCoalTowns.Heap.ToSegment(f, town.Street[i], town.Street[i + 1]));

            var works = town.Models.Where(m => GeneratedModels.BaseOf(m.Name) is "tipple" or "headframe" or "powerhouse" or "vent_house" or "mine_portal").Select(m => Box(town, m)).ToList();
            var houses = town.Rows.SelectMany(r => r).ToList();
            Assert.All(houses, h => Assert.All(works, f => Assert.True(MathF.Max(f.Position.X - h.End.X, h.Position.X - f.End.X) >= WorksKeep - 0.5f, $"{at}: a house at u {h.Position.X:0} stands among the works")));
            Assert.True(town.Street.Count >= 2, $"{at} has no main street");
            var road = g.Farms.FirstOrDefault(f => f.Origin == town.Origin && f.Yard == null);
            Assert.True(road != null, $"{at}: its main street is not laid");
            Assert.All(town.Street.Skip(1).SkipLast(1), s => Assert.True(road.Plots.Any(q => q.Holds(World(s).X, World(s).Y)), $"{at}: its main street is not laid at u {s.X:0}"));

            // The road's middle and edges every 2 m along the street stand on no building.
            for (int i = 0; i + 1 < town.Street.Count; i++)
            {
                for (float s = 0f; s < 1f; s += 2f / MathF.Max(town.Street[i].DistanceTo(town.Street[i + 1]), 2f))
                {
                    var c = town.Street[i].Lerp(town.Street[i + 1], s);
                    foreach (var p in new[] { c, c + new Vector2(0f, w), c - new Vector2(0f, w) })
                        Assert.DoesNotContain(town.Footprints, f => f.HasPoint(p));
                }
            }

            // Lamps along the upper edge, off the road.
            var lit = lamps.Select(l => Frame(new Vector2(l.Position.X, l.Position.Z))).Where(f => f.X >= town.Street[0].X && f.X <= town.Street[^1].X && Off(f) < w + 3f).OrderBy(f => f.X).ToList();
            Assert.All(lit, f => Assert.True(Off(f) > w + 0.5f, $"{at}: a lamp at u {f.X:0} stands in the street"));
            Assert.True(lit.Count >= 2, $"{at}: {lit.Count} lamps line its main street");
            Assert.All(lit.Zip(lit.Skip(1)), p => Assert.True(p.Second.X - p.First.X <= LampGap, $"{at}: no lamp from u {p.First.X:0} to {p.Second.X:0}"));

            // Joined: the pieces touching end to end reach from the flared mouth to the street.
            var mouth = road.Plots.Select(q => q.Road!).Where(r => MathF.Max(r.HalfA, r.HalfB) > w + 1f).ToList();
            var reached = new HashSet<GeneratedRoads.Piece>(mouth);
            var edge = new Queue<GeneratedRoads.Piece>(mouth);
            while (edge.Count > 0)
            {
                var r = edge.Dequeue();
                foreach (var n in road.Plots.Select(q => q.Road!).Where(n => !reached.Contains(n) && new[] { n.A, n.B }.Any(e => e.DistanceTo(r.A) < 0.5f || e.DistanceTo(r.B) < 0.5f)))
                {
                    reached.Add(n);
                    edge.Enqueue(n);
                }
            }
            bool meets = reached.Any(r => Off(Frame(r.A.Lerp(r.B, 0.5f))) < 1f);
            joined += meets ? 1 : 0;
            output.WriteLine($"{at}: {houses.Count} houses, main street of {town.Street.Count} stations, {lit.Count} lamps along it, {(meets ? "meets a road out" : mouth.Count > 0 ? "beside a road out" : "no road out")}");
        }
        return joined;
    }

    internal static void Check(GeneratedWorld.Grid g, ITestOutputHelper output)
    {
        var t = g.Profile.CoalTowns;
        var rail = g.Lines!.Rail!;
        Assert.InRange(g.CoalTowns.Count, 0, Math.Min(t.TownsMax, rail.Sidings.Count));
        var forest = ForestCover.Of(g);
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
                    Assert.True(forest == null || forest.DensityAt(p.X, p.Y) <= 0f, $"seed {g.Seed}: forest on the {name} at {p}");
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
                Assert.True(forest == null || forest.DensityAt(top.X, top.Y) <= 0f);
            }
            var smoke = 0.5f * (town.Heaps[0].A + town.Heaps[0].B);
            Assert.Equal(new Vector2(smoke.X, smoke.Y), new Vector2(town.Smoke.X, town.Smoke.Z));
        }
    }

    // A placed model's footprint in its town's frame.
    internal static Rect2 Box(GeneratedCoalTowns.Town town, GeneratedWorld.PlacedObject m)
    {
        var b = GeneratedModels.FootingOf(m.Name)!;
        var q = new Vector2(m.Position.X, m.Position.Z) - town.Origin;
        float u = q.Dot(town.Along), v = q.Dot(town.Up);
        // The front (+z) faces down the frame's v; +x runs along u or against it.
        var x = new Vector2(MathF.Cos(Mathf.DegToRad(m.Heading)), MathF.Sin(Mathf.DegToRad(m.Heading)));
        float o = MathF.Sign(x.Dot(town.Along));
        float u0 = o > 0 ? u + b.X0 : u - b.X1;
        return new Rect2(u0, v - b.Z1, b.X1 - b.X0, b.Z1 - b.Z0);
    }

    // World points every 4 m or less over a footprint.
    internal static IEnumerable<Vector2> Grid(GeneratedCoalTowns.Town town, Rect2 box)
    {
        int nu = (int)MathF.Ceiling(box.Size.X / 4f), nv = (int)MathF.Ceiling(box.Size.Y / 4f);
        for (int j = 0; j <= nv; j++)
        {
            for (int i = 0; i <= nu; i++)
                yield return town.Origin + (town.Along * (box.Position.X + (box.Size.X * i / nu))) + (town.Up * (box.Position.Y + (box.Size.Y * j / nv)));
        }
    }
}
