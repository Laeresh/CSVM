using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The survey grid and the valley farms in one world, drawn from shared inputs. Farms along a rail and section
/// lines in a world with no valley, and camps in a world without farms.
/// No shipped biome lays either. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class FarmLayoutsTests
{
    private static readonly Lazy<GeneratedWorld.Grid> Both = new(() => Solve(Mixed()));

    private static readonly Lazy<GeneratedWorld.Grid> Plain = new(() => GeneratedWorld.Solve(
        SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, "plains.json")), Farmed("rails", "section_lines")), 1)!);

    private readonly ITestOutputHelper _out;

    public FarmLayoutsTests(ITestOutputHelper output) => _out = output;

    /// <summary>One set of crop shares grows corn and hay in both layouts, and one question answers for both.</summary>
    [Fact]
    public void EitherLayoutGrowsCornAndHay()
    {
        var g = Both.Value;
        foreach (var crop in new[] { GeneratedFarms.Crop.Corn, GeneratedFarms.Crop.Hay })
        {
            var quads = Quads(g).Where(q => g.FieldAt(q.Qx, q.Qz) == (GeneratedWorld.Field)crop).Select(q => q.Box.GetCenter()).ToList();
            var plots = g.Farms.SelectMany(f => f.Fields).Where(p => p.Crop == crop).Select(p => p.Middle).ToList();
            _out.WriteLine($"{crop}: {quads.Count} survey quads, {plots.Count} valley fields");
            Assert.True(quads.Count > 0 && plots.Count > 0, $"{crop} grows on {quads.Count} survey quads and {plots.Count} valley fields");
            string file = (crop == GeneratedFarms.Crop.Corn ? g.Profile.Grounds.Corn : g.Profile.Grounds.Hay)!.Texture;
            Assert.All(quads.Concat(plots), p =>
            {
                Assert.Equal(crop, g.LaidAt(p.X, p.Y));
                Assert.Equal(g.ScouredAt(p.X, p.Y) ? g.Profile.Grounds.Scoured!.Texture : file, GeneratedMap.LaidGround(g, p.X, p.Y));
            });
        }
    }

    /// <summary>A valley farmstead takes a fence open at its lane, trees round its house and a windbreak. The
    /// fence stands in its turned yard, clear of its models. With the switches off it takes none.</summary>
    [Fact]
    public void AValleyFarmsteadHasAFenceAndTrees()
    {
        var g = Both.Value;
        var trees = GeneratedTrees.Place(g).Select(t => new Vector2(t.At.X, t.At.Z)).ToList();
        var steads = GeneratedFences.Lay(g, Array.Empty<GeneratedTrees.Tree>()).Where(s => s.Farm.Plots.Count > 0).ToList();
        Assert.NotEmpty(steads);
        Assert.Equal(g.Farms.Count(f => f.Yard != null), steads.Count);
        int yardTrees = 0, belts = 0;
        foreach (var s in steads)
        {
            var farm = g.Farms.Single(f => f.Yard == s.Farm.Centre);
            Assert.True(s.Spans.Count > 60, $"the farm at {s.Farm.Centre} has {s.Spans.Count} fence spans");
            foreach (var p in s.Spans.SelectMany(x => new[] { x.A, x.B }).Concat(s.Posts))
            {
                Assert.True(farm.YardDistance(p) <= 0f, $"a fence at {p} stands off the yard at {s.Farm.Centre}");
                Assert.All(farm.Models, m => Assert.True(p.DistanceTo(new Vector2(m.Position.X, m.Position.Z)) > GeneratedModels.FootingOf(m.Name)!.Half.X, $"a fence at {p} on the {m.Name}"));
            }
            // The gate lies toward the valley floor, where the lane climbs to the yard.
            Assert.True((s.Gate - s.Farm.Centre).Normalized().Dot(farm.Front) > 0.999f);
            Assert.DoesNotContain(s.Spans, x => ((x.A + x.B) / 2f).DistanceTo(s.Gate) < 8f);
            yardTrees += trees.Count(t => farm.YardDistance(t) <= 0f);
            belts += trees.Count(t => farm.YardDistance(t) is > 0f and < 30f);
        }
        _out.WriteLine($"{steads.Count} valley farmsteads, {yardTrees} yard trees, {belts} windbreak trees");
        Assert.True(yardTrees >= steads.Count && belts > 10 * steads.Count, $"{steads.Count} farmsteads, {yardTrees} yard trees, {belts} windbreak trees");

        var shipped = ParallelRidgesTests.SeedOne.Value;
        Assert.Contains(shipped.Farmsteads, _ => true);
        Assert.Empty(GeneratedFences.Lay(shipped, Array.Empty<GeneratedTrees.Tree>()));
        Assert.Empty(GeneratedTrees.Place(shipped));
    }

    /// <summary>No plot of a valley farm, a camp or a road lies on a survey field or a track's paint.</summary>
    [Fact]
    public void ValleyFarmsAndCampsKeepOffSurveyFieldsAndTracks()
    {
        var g = Both.Value;
        Assert.Contains(g.Farms, f => f.Fields.Any());
        AssertOffSurvey(g, _out);
    }

    /// <summary>On the Plains, which have no valley, the farms lie in blocks along the rail and along section lines, square to them.
    /// They keep off the rail, the survey's tracks and fields and one another.</summary>
    [Fact]
    public void FarmsFollowARailAndSectionLines()
    {
        var g = Plain.Value;
        Assert.Empty(g.ValleyLines);
        GeneratedFarmsTests.Check(g, _out, 16f);
        AssertOffSurvey(g, _out);
        var rail = g.Lines!.Rail!;
        float x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        var sections = new[] { (g.SurveyX, true), (g.SurveyZ, false) }.SelectMany(s => s.Item1.Where(l => l.Level == 2).Select(l => (At: (s.Item2 ? x0 : z0) + (l.Edge * GeneratedWorld.MeshMetres), X: s.Item2))).ToList();
        int byRail = 0, bySection = 0, beside = 0;
        foreach (var farm in g.Farms)
        {
            // A block's plots by its line: the nearest one's nearest corner.
            float near = farm.Plots.Min(p => p.Corners.Min(c => (c - farm.Origin).Dot(farm.Side)));
            beside += near < 60f ? 1 : 0;
            if (sections.Any(s => MathF.Abs((s.X ? farm.Origin.X : farm.Origin.Y) - s.At) < 0.1f && MathF.Abs(s.X ? farm.Along.X : farm.Along.Y) < 1e-3f))
            {
                bySection++;
                continue;
            }
            byRail++;
            var n = rail.Nearest(farm.Origin.X, farm.Origin.Y, 1f);
            Assert.True(n != null, $"a block at {farm.Origin} starts on no followed line");
            Assert.True(farm.Along.Dot(n.Value.Point.Direction) > 0.9f, $"a block at {farm.Origin} lies across the rail");
        }
        _out.WriteLine($"{byRail} blocks by the rail, {bySection} by section lines, {beside} of them within 60 m");
        Assert.True(byRail >= 5 && bySection >= 5, $"{byRail} blocks by the rail, {bySection} by section lines");
        Assert.True(beside > 0.7f * g.Farms.Count, $"{beside} of {g.Farms.Count} blocks lie beside their line");
    }

    /// <summary>A rail's floor is the ground past its earthwork, not the formation on its fill or in its cut. Its points
    /// lie 64 m apart, as a valley's floor has them. It breaks at every bridge, viaduct and tunnel. A section line's is the ground.</summary>
    [Fact]
    public void AFollowedLinesFloorIsTheGroundBesideIt()
    {
        var g = Plain.Value;
        var rail = g.Lines!.Rail!;
        var spans = rail.Viaducts.Concat(rail.Tunnels).Select(s => (s.From, s.To)).Concat(rail.Bridges.Select(b => (b.From, b.To))).ToList();
        int cut = 0, fill = 0;
        Assert.NotEmpty(spans);
        foreach (var line in GeneratedFarms.Lines["rails"].Of(g))
        {
            float before = 0f;
            for (int k = 0; k < line.Count; k++)
            {
                var p = new Vector2(line[k].X, line[k].Z);
                Assert.True(k == 0 || MathF.Abs(p.DistanceTo(new Vector2(line[k - 1].X, line[k - 1].Z)) - 64f) < 1f);
                var at = rail.Nearest(p.X, p.Y, 1f)!.Value.Point;
                Assert.DoesNotContain(spans, s => k > 0 && s.To > before + 1f && s.From < at.Along - 1f);
                before = at.Along;
                var side = at.Direction.Orthogonal() * 140f;
                float[] ground = { g.HeightAt(p.X + side.X, p.Y + side.Y), g.HeightAt(p.X - side.X, p.Y - side.Y) };
                (cut, fill) = (cut + (at.Water < ground.Min() - 3f ? 1 : 0), fill + (at.Water > ground.Max() + 3f ? 1 : 0));
                Assert.True(MathF.Abs(line[k].Y - ground.Min()) < 2f, $"the rail's floor at {p} is {line[k].Y:0.0}, the ground {ground[0]:0.0} and {ground[1]:0.0}, the formation {at.Water:0.0}");
            }
        }
        _out.WriteLine($"{cut} points in a cut, {fill} on a fill");
        Assert.True(cut > 0 && fill > 0, $"{cut} points in a cut, {fill} on a fill");
        Assert.All(GeneratedFarms.Lines["section_lines"].Of(g).SelectMany(l => l), p => Assert.Equal(g.HeightAt(p.X, p.Z), p.Y));
    }

    /// <summary>A profile lays camps with no farms, and names no crop and no yard for them. Their dirt, its fringe and their
    /// tracks draw in materials of their own. Release tier: it solves and draws a world of its own.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void AProfileLaysCampsWithoutFarms()
    {
        var a = ParallelRidgesTests.Profile;
        var none = new Dictionary<string, double>();
        var alone = BiomeProfile.Parse((a with
        {
            Grounds = a.Grounds with { WheatRipe = null, WheatYoung = null, Fallow = null, Stubble = null, Corn = null, Hay = null, Yard = null },
            Fields = a.Fields with { CornShare = 0, HayShare = 0 },
            Farms = a.Farms with { FarmsMax = 0, Kits = none, YardTexture = string.Empty },
            CoalTowns = a.CoalTowns with { TownsMin = 0, TownsMax = 0, Kits = none },
        }).ToJson());
        var gz = GeneratedWorldTests.HandBuiltWorld(out _, out _, out _);
        GeneratedWorld.Apply(gz, 1, Tiles(alone));
        var g = gz.Generated!;
        _out.WriteLine($"{string.Join("/", g.Camps.Select(c => c.Kind))}");
        Assert.NotEmpty(g.Camps);
        Assert.Empty(g.Farmsteads);
        Assert.All(g.Farms.SelectMany(f => f.Plots), p => Assert.True(p.Crop is GeneratedFarms.Crop.Dirt or GeneratedFarms.Crop.Lane, $"a {p.Crop} plot"));
        int Drawn(string texture, bool over)
        {
            int m = gz.Materials.FindIndex(x => x.TextureName == texture + ".tif");
            return gz.Meshes.Sum(x => x.Polygons.Count(q => over ? q.OverlayPasses?.Any(o => o.MaterialIndex == m) ?? false : q.MaterialIndex == m));
        }
        Assert.True(Drawn(a.Camps.DirtTexture, false) > 0, "the camps draw no dirt");
        Assert.True(Drawn(a.Farms.FringeTexture, true) > 0, "the camps draw no fringe");
        Assert.True(Drawn(a.Roads.Texture, true) > 0, "the camps draw no track");
        Assert.DoesNotContain(gz.Materials, m => m.TextureName is ".tif" or "_edge.tif");
    }

    /// <summary>The survey's tracks and the roads take their picture from either group, and two names are refused. A yard
    /// the farms do not name is the settlements'.</summary>
    [Fact]
    public void ATrackAndAYardAreNamedOnce()
    {
        var p = Mixed();
        Assert.Equal("dirt_track_edge", (p with { Roads = p.Roads with { Texture = string.Empty } }).TrackPicture);
        Assert.Equal("dirt_track_edge", (p with { Fields = p.Fields with { TrackEdge = string.Empty } }).TrackPicture);
        Assert.Throws<System.Text.Json.JsonException>(() => BiomeProfile.Parse((p with { Roads = p.Roads with { Texture = "farm_yard_edge" } }).ToJson()));
        Assert.Equal(("farm_yard", "farm_yard_edge"), p.FarmYard);
        Assert.Equal(("plain", "plain_edge"), (p with { Grounds = p.Grounds with { Yard = new() { Texture = "plain", Edge = "plain_edge" } }, Farms = p.Farms with { YardTexture = string.Empty } }).FarmYard);
    }

    // The Plains with Appalachia's valley farms along `lines`, half its quarter sections left to them. The
    // sections are larger and the blocks shallower, so the world holds few enough plots to check.
    internal static BiomeProfile Farmed(params string[] lines)
    {
        var a = ParallelRidgesTests.Profile;
        var p = BiomeProfile.Named("plains")!;
        return BiomeProfile.Parse((p with
        {
            Grounds = p.Grounds with { Corn = a.Grounds.Corn, Hay = a.Grounds.Hay },
            Fields = p.Fields with { SectionMetres = 4800f, PastureShare = 0.5, WheatShare = 0.3, CornShare = 0.2, HayShare = 0.2 },
            Farms = a.Farms with { Lines = lines, Reach = 250f },
            Roads = a.Roads,
        }).ToJson());
    }

    // No plot lies on a survey field or a track's paint, and many lie near one.
    internal static void AssertOffSurvey(GeneratedWorld.Grid g, ITestOutputHelper output)
    {
        int near = 0;
        var found = new List<string>();
        var laid = Quads(g).Where(q => g.FieldAt(q.Qx, q.Qz) != GeneratedWorld.Field.None || g.TrackAt(q.Qx, q.Qz, 1, 0) || g.TrackAt(q.Qx, q.Qz, 0, 1)).ToList();
        foreach (var plot in g.Farms.SelectMany(f => f.Plots))
        {
            var reach = plot.Bounds.Grow(100f);
            foreach (var (qx, qz, box) in laid.Where(q => q.Box.Intersects(reach)))
            {
                bool field = g.FieldAt(qx, qz) != GeneratedWorld.Field.None;
                near += field ? 1 : 0;
                if (field && GeneratedFarms.Overlap(plot, Box(box)))
                    found.Add($"a {plot.Crop} at {plot.Middle} on the field at {box.Position}");
                if ((g.TrackAt(qx, qz, 1, 0) && GeneratedFarms.Overlap(plot, Box(new Rect2(box.End.X - 3f, box.Position.Y, 6f, box.Size.Y))))
                    || (g.TrackAt(qx, qz, 0, 1) && GeneratedFarms.Overlap(plot, Box(new Rect2(box.Position.X, box.End.Y - 3f, box.Size.X, 6f)))))
                    found.Add($"a {plot.Crop} at {plot.Middle} on a track by {box.Position}");
            }
        }
        output.WriteLine($"{g.Farms.Sum(f => f.Fields.Count())} valley fields, {g.Camps.Count} camps, {near} plot and survey quad pairs within 100 m");
        Assert.True(near > 100, $"{near} pairs lie near each other");
        Assert.True(found.Count == 0, $"{found.Count}: {string.Join("; ", found.Take(8))}");
    }

    // Appalachia with the Plains' survey grid, settlements and trees, its valley farms fenced.
    private static BiomeProfile Mixed()
    {
        var a = ParallelRidgesTests.Profile;
        var p = BiomeProfile.Named("plains")!;
        return BiomeProfile.Parse((a with
        {
            Grounds = a.Grounds with { Scoured = p.Grounds.Scoured, Yard = p.Grounds.Yard, Waste = a.Grounds.Yard },
            // Smaller fields on steeper ground than the Plains', so the survey takes part of each valley.
            Fields = p.Fields with { SectionMetres = 512f, MaxSlope = 0.3f, TrackSlope = 0.3f, BedAbove = 1f, KeepShare = 0.5f, PastureShare = 0,
                WheatShare = 0.15, FallowShare = 0.1, CornShare = 0.35, HayShare = 0.3 },
            Settlements = p.Settlements,
            Trees = p.Trees with { FarmBeltShare = 1, MaxSlope = 0.3f },
            Farms = a.Farms with { Fences = true },
        }).ToJson());
    }

    private static SeamTiles Tiles(BiomeProfile profile) => SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, "appalachia.json")), profile);

    private static GeneratedWorld.Grid Solve(BiomeProfile profile) => GeneratedWorld.Solve(Tiles(profile), 1)!;

    private static IEnumerable<(int Qx, int Qz, Rect2 Box)> Quads(GeneratedWorld.Grid g)
    {
        const float Q = GeneratedWorld.MeshMetres;
        float x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        for (int qz = 0; qz < g.Quads; qz++)
        {
            for (int qx = 0; qx < g.Quads; qx++)
                yield return (qx, qz, new Rect2(x0 + (qx * Q), z0 + (qz * Q), Q, Q));
        }
    }

    private static GeneratedFarms.Plot Box(Rect2 b) => GeneratedFarms.Plot.Of(
        new[] { b.Position, new Vector2(b.End.X, b.Position.Y), b.End, new Vector2(b.Position.X, b.End.Y) }, GeneratedFarms.Crop.Lane, Colors.White, Vector2.Right);
}
