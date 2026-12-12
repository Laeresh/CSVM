using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3;
using CSVM.Session.Career;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>Coal towns, settlements and tree belts in biomes that ship with none. Coal towns stand among the Plains' survey fields,
/// and all three on the desert. The rules are read off the world's own records, not asked of the placer. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class SharedTownsTests
{
    private const float Q = GeneratedWorld.MeshMetres;

    private static readonly Lazy<GeneratedWorld.Grid> Plains = new(() => Solve("plains", Coal("plains"), 1)),
        Desert = new(() => Solve("desert", Settled(), 2));

    private readonly ITestOutputHelper _out;

    public SharedTownsTests(ITestOutputHelper output) => _out = output;

    /// <summary>Coal towns beside survey fields hold a coal town's own rules, on the Plains and on a settled desert. They keep
    /// off fields, tracks and settlements, and plants, stones and belts keep off them.</summary>
    [Theory]
    [InlineData("plains")]
    [InlineData("desert")]
    public void CoalTownsStandClearOfASurveyGrid(string biome)
    {
        var g = (biome == "plains" ? Plains : Desert).Value;
        Assert.NotEmpty(g.CoalTowns);
        Assert.NotEmpty(g.Settlements);
        Assert.Contains(Quads(g), q => g.FieldAt(q.X, q.Z) != GeneratedWorld.Field.None);
        GeneratedCoalTownsTests.Check(g, _out);
        AssertClear(g);

        // The sites a career names hold each as a town.
        var sites = GeneratedSites.From(g).Settlements;
        Assert.All(g.CoalTowns, t => Assert.Contains(sites, s => s.Kind == GeneratedSettlements.Town && new Vector2(s.Position.X, s.Position.Z).DistanceTo(t.Bounds.GetCenter()) < 1f));
        var mask = GeneratedWorld.DensityMask(g);
        Assert.All(g.CoalTowns.SelectMany(Ground), p => Assert.Equal(0, mask.TexelAt(p.X, p.Y)));
        var standing = GeneratedStones.Place(g).Select(s => new Vector2(s.At.X, s.At.Z)).Concat(GeneratedTrees.Place(g).Select(t => new Vector2(t.At.X, t.At.Z))).ToList();
        foreach (var town in g.CoalTowns)
        {
            var boxes = Boxes(town).ToList();
            Assert.DoesNotContain(standing.Where(town.Bounds.HasPoint), p => boxes.Any(b => b.HasPoint(Local(town, p))) || town.Heaps.Any(h => ToCrest(h, p) < h.Radius));
        }
    }

    /// <summary>A coal town's gravel is its waste and a farm's the yard, and no quad lies by both.</summary>
    [Fact]
    public void ATownsWasteAndAFarmsYardAreTwoGrounds()
    {
        var g = Plains.Value;
        Assert.Equal(("farm_yard", "appalachia_culm"), (g.Profile.Grounds.Yard!.Texture, g.Profile.Waste!.Texture));
        var gravel = Quads(g).Where(q => g.GravelAt(q.X, q.Z)).ToList();
        var works = g.CoalTowns.SelectMany(t => t.Models).Select(m => new Vector2(m.Position.X, m.Position.Z)).ToList();
        // A barn's yard is wider than its approach by half a quad's middle.
        bool Farmed((int X, int Z, Rect2 Box) q) => g.Settlements.Any(s => s.Area.Grow(10f).HasPoint(q.Box.GetCenter()));
        var waste = gravel.Where(q => !Farmed(q)).ToList();
        Assert.True(waste.Count > 0 && waste.Count < gravel.Count, $"{waste.Count} of {gravel.Count} gravel quads are waste");
        Assert.All(gravel, q => Assert.Equal(!Farmed(q), g.WasteAt(q.X, q.Z)));
        Assert.All(waste, q => Assert.Contains(works, w => q.Box.Grow(20f).HasPoint(w)));
    }

    /// <summary>The desert lays the Plains' farmsteads, towns and barns on its own survey grid, off its rock, pads and
    /// landforms. Its belts stand along section lines and farm yards, in the three trees its own profile names.</summary>
    [Fact]
    public void TheDesertHoldsSettlementsAndBelts()
    {
        var g = Desert.Value;
        Assert.All(new[] { GeneratedSettlements.Farm, GeneratedSettlements.Derelict, GeneratedSettlements.Town, GeneratedSettlements.Barn }, k => Assert.Contains(g.Settlements, s => s.Kind == k));
        Assert.Equal(new[] { "pine", "hemlock", "deadtree" }, GeneratedTrees.Named(g.Profile.Trees).Select(t => t!.Model));
        var feet = Feet(g);
        foreach (var s in g.Settlements)
        {
            foreach (var p in Lattice(s.Area.Grow(-1f), 14f))
            {
                string at = $"the {s.Kind} at {s.Centre}, ({p.X:0},{p.Y:0})";
                Assert.False(g.RockAt(p.X, p.Y) || g.WaterAt(p.X, p.Y) || g.PadAt(p.X, p.Y), $"{at} is on rock, water or a pad");
                Assert.False(g.Lines?.Rail?.Within(p.X, p.Y, 8f) ?? false, $"{at} is on the rail");
                Assert.DoesNotContain(feet, f => f.At.DistanceTo(p) < f.Foot);
            }
        }
        var trees = GeneratedTrees.Place(g);
        var t = g.Profile.Trees;
        float x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent, reach = t.OffsetMetres + (t.RowsMax * t.RowMetres) + 4f;
        var lines = g.SurveyX.Where(l => l.Level == 2).Select(l => (X: true, At: x0 + (l.Edge * Q))).Concat(g.SurveyZ.Where(l => l.Level == 2).Select(l => (X: false, At: z0 + (l.Edge * Q)))).ToList();
        int belt = 0;
        foreach (var tree in trees)
        {
            var p = new Vector2(tree.At.X, tree.At.Z);
            bool yard = g.Settlements.Any(s => s.Area.Grow(40f).HasPoint(p));
            belt += yard ? 0 : 1;
            Assert.True(yard || lines.Any(l => MathF.Abs((l.X ? p.X : p.Y) - l.At) < reach), $"a tree at {p} by no section line or yard");
        }
        _out.WriteLine($"{string.Join(" ", g.Settlements.GroupBy(s => s.Kind).Select(s => $"{s.Key} {s.Count()}"))}; {belt} of {trees.Count} trees in section belts, {string.Join(" ", trees.GroupBy(x => x.Species).Select(s => $"{s.Key} {s.Count()}"))}");
        Assert.True(belt > 300, $"{belt} belt trees");
        Assert.Equal(3, trees.Select(x => x.Species).Distinct().Count());
    }

    /// <summary>Seeds 1 to 20 of the Plains, the desert and a settled desert hold the rules. The count of worlds with a coal town
    /// is printed.</summary>
    [Theory]
    [InlineData("plains", false, 12)]
    [InlineData("desert", false, 10)]
    [InlineData("desert", true, 1)]
    [Trait("Tier", "Release")]
    public void ManySeedsHoldCoalTowns(string biome, bool settled, int least)
    {
        var profile = settled ? Settled() : Coal(biome);
        var worlds = new (bool Rail, int Sidings, int Towns, int Houses)[21];
        Parallel.For(1, 21, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
        {
            var g = Solve(biome, profile, seed);
            if (g.Lines?.Rail != null)
                GeneratedCoalTownsTests.Check(g, _out);
            AssertClear(g);
            worlds[seed] = (g.Lines?.Rail != null, g.Lines?.Rail?.Sidings.Count ?? 0, g.CoalTowns.Count, g.CoalTowns.Sum(t => t.Rows.Sum(r => r.Count)));
        });
        var all = worlds.Skip(1).ToList();
        _out.WriteLine($"{biome}{(settled ? " with a survey grid" : string.Empty)}: of 20 worlds {all.Count(w => w.Rail)} have a rail and {all.Count(w => w.Towns > 0)} a coal town; {all.Sum(w => w.Towns)} towns ({string.Join(" ", all.Select(w => w.Towns))}) at {all.Sum(w => w.Sidings)} sidings ({string.Join(" ", all.Select(w => w.Sidings))}), {all.Sum(w => w.Houses)} houses");
        Assert.True(all.Count(w => w.Towns > 0) >= least, $"{all.Count(w => w.Towns > 0)} worlds hold a coal town");
    }

    /// <summary>A tipple whose feet all miss a wash does not stand over one. Release tier: the one world in 120 where it came up.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void ATippleSpansNoWash()
    {
        var g = Solve("desert", Coal("desert"), 102);
        Assert.NotEmpty(g.CoalTowns);
        AssertClear(g);
    }

    /// <summary>The drawn Plains shows coal waste in its coal towns alone and the farm yard outside them. Release tier: it draws a world.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void EachGroundIsDrawnWhereItIsLaid()
    {
        var gz = GeneratedWorldTests.HandBuiltWorld(out _, out _, out _);
        GeneratedWorld.Apply(gz, 1, Tiles("plains", Coal("plains")));
        var g = gz.Generated!;
        List<Vector2> Drawn(string texture)
        {
            int m = gz.Materials.FindIndex(x => x.TextureName == texture + ".tif");
            return gz.Meshes.SelectMany(x => x.Polygons.Where(p => p.MaterialIndex == m).Select(p => p.VertexIndices.Aggregate(Vector3.Zero, (a, v) => a + x.Vertices[v]) / p.VertexIndices.Count)).Select(v => new Vector2(v.X, v.Z)).ToList();
        }
        var (waste, yard) = (Drawn("appalachia_culm"), Drawn("farm_yard"));
        _out.WriteLine($"{waste.Count} waste and {yard.Count} yard polygons, {g.CoalTowns.Count} towns");
        Assert.True(waste.Count > 100 && yard.Count > 100);
        Assert.All(waste, p => Assert.True(g.CoalTowns.Any(t => t.Distance(p) < 120f) && !g.Settlements.Any(s => s.Area.HasPoint(p)), $"waste at {p}"));
        Assert.All(yard, p => Assert.True(g.Settlements.Any(s => s.Area.Grow(Q).HasPoint(p)), $"a yard at {p}"));
        Assert.All(g.CoalTowns.SelectMany(t => t.Heaps), h => Assert.Contains(waste, p => ToCrest(h, p) < h.Radius));
    }

    // The shipped biome with Appalachia's coal towns and its waste ground.
    private static BiomeProfile Coal(string biome)
    {
        var a = ParallelRidgesTests.Profile;
        var p = BiomeProfile.Named(biome)!;
        return BiomeProfile.Parse((p with { CoalTowns = a.CoalTowns, Grounds = p.Grounds with { Waste = a.Grounds.Yard } }).ToJson());
    }

    // The desert with coal towns and the Plains' survey grid, settlements and trees, the trees in models of its own choice.
    private static BiomeProfile Settled()
    {
        var p = BiomeProfile.Named("plains")!;
        var d = Coal("desert");
        BiomeProfile.TreeLook Tree(string folder, string model, float width) => new() { Folder = folder, Model = model, Far = model + "_far", Width = width };
        return BiomeProfile.Parse((d with
        {
            Grounds = d.Grounds with { WheatRipe = p.Grounds.WheatRipe, WheatYoung = p.Grounds.WheatYoung, Fallow = p.Grounds.Fallow, Stubble = p.Grounds.Stubble, Scoured = p.Grounds.Scoured, Yard = p.Grounds.Yard },
            Fields = p.Fields,
            Settlements = p.Settlements,
            Trees = p.Trees with { MiddleTree = Tree("APPALACHIA", "pine", 9f), OuterTree = Tree("APPALACHIA", "hemlock", 7f), DeadTree = Tree("PLAINS", "deadtree", 6f) },
        }).ToJson());
    }

    private static SeamTiles Tiles(string biome, BiomeProfile profile) => SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, biome + ".json")), profile);

    private static GeneratedWorld.Grid Solve(string biome, BiomeProfile profile, int seed) => GeneratedWorld.Solve(Tiles(biome, profile), seed)!;

    private static IEnumerable<(int X, int Z, Rect2 Box)> Quads(GeneratedWorld.Grid g) => Enumerable.Range(0, g.Quads * g.Quads).Select(k => (k % g.Quads, k / g.Quads,
        new Rect2(g.Centre.X - g.HalfExtent + (k % g.Quads * Q), g.Centre.Y - g.HalfExtent + (k / g.Quads * Q), Q, Q)));

    private static List<(Vector2 At, float Foot)> Feet(GeneratedWorld.Grid g) =>
        g.Mesas.Append(g.Butte ?? default).Select(b => (new Vector2(b.X, b.Z), b.Foot)).Concat(g.Landmarks.Select(l => (new Vector2(l.Position.X, l.Position.Z), l.Radius))).ToList();

    private static IEnumerable<Vector2> Lattice(Rect2 box, float step)
    {
        for (float z = box.Position.Y; z <= box.End.Y; z += step)
        {
            for (float x = box.Position.X; x <= box.End.X; x += step)
                yield return new Vector2(x, z);
        }
    }

    // The buildings' footprints in the town's frame, read back from the models placed, its cars aside.
    private static IEnumerable<Rect2> Boxes(GeneratedCoalTowns.Town town) =>
        town.Models.Where(m => GeneratedModels.BaseOf(m.Name) is not ("hopper_loaded" or "hopper_empty" or "locomotive")).Select(m => GeneratedCoalTownsTests.Box(town, m));

    private static Vector2 Local(GeneratedCoalTowns.Town town, Vector2 p) => new((p - town.Origin).Dot(town.Along), (p - town.Origin).Dot(town.Up));

    private static float ToCrest(GeneratedCoalTowns.Heap h, Vector2 p) =>
        p.DistanceTo(h.A == h.B ? h.A : h.A.Lerp(h.B, Math.Clamp((p - h.A).Dot(h.B - h.A) / (h.B - h.A).LengthSquared(), 0f, 1f)));

    private static IEnumerable<Vector2> Heaped(GeneratedCoalTowns.Town town) =>
        town.Heaps.SelectMany(h => Lattice(new Rect2(h.A, Vector2.Zero).Expand(h.B).Grow(h.Radius), 8f).Where(p => ToCrest(h, p) < h.Radius));

    private static IEnumerable<Vector2> Ground(GeneratedCoalTowns.Town town) => Boxes(town).SelectMany(b => GeneratedCoalTownsTests.Grid(town, b)).Concat(Heaped(town));

    // No building or heap on a field, a track, a settlement, a wash, a landform's foot or another feature's model.
    private static void AssertClear(GeneratedWorld.Grid g)
    {
        var feet = Feet(g);
        float x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        foreach (var town in g.CoalTowns)
        {
            string at = $"{g.Profile.Biome} {g.Seed}: the coal town at {town.Origin}";
            var own = town.Models.ToHashSet();
            var others = g.Objects.Where(o => !own.Contains(o)).Select(o => (At: new Vector2(o.Position.X, o.Position.Z), o.Radius)).Where(o => town.Bounds.Grow(200f).HasPoint(o.At)).ToList();
            void Off(IEnumerable<Vector2> points, float settled)
            {
                foreach (var p in points)
                {
                    int qx = (int)MathF.Floor((p.X - x0) / Q), qz = (int)MathF.Floor((p.Y - z0) / Q);
                    Assert.True(g.FieldAt(qx, qz) == GeneratedWorld.Field.None && g.LotFieldAt(qx, qz) == GeneratedWorld.Field.None, $"{at} stands on a field at {p}");
                    Assert.False(GeneratedSettlements.TrackNear(g, p, 3.5f), $"{at} stands on a track at {p}");
                    Assert.True(!g.Settlements.Any(s => s.Area.Grow(settled).HasPoint(p)), $"{at} stands by a settlement at {p}");
                    Assert.True(g.Bed(p.X, p.Y) <= 0f && g.GroundAt(qx, qz) is GeneratedWorld.Ground.Sand or GeneratedWorld.Ground.Scrub, $"{at} stands in a wash or on {g.GroundAt(qx, qz)} at {p}");
                    Assert.True(!feet.Any(f => f.At.DistanceTo(p) < f.Foot), $"{at} stands on a landform at {p}");
                    Assert.True(!others.Any(o => o.At.DistanceTo(p) < o.Radius), $"{at} stands on a model at {p}");
                }
            }
            Off(Boxes(town).SelectMany(b => GeneratedCoalTownsTests.Grid(town, b)), 20f);
            Off(Heaped(town), 50f);
        }
        // A quad a heap's cut draws holds no field of its own, nor one run back in.
        Assert.DoesNotContain(Quads(g), q => g.HeapsOn(q.X, q.Z) != null && (g.FieldAt(q.X, q.Z) != GeneratedWorld.Field.None || g.LotFieldAt(q.X, q.Z) != GeneratedWorld.Field.None));
    }
}
