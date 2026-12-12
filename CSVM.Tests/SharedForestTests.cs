using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The closed forest in biomes that ship with none, on profiles these tests alone build. The forest is closed
/// wherever it may stand, so each clearing is the work of its own rule. The rules are read off the world's records.</summary>
[Trait("Tier", "Quick")]
public class SharedForestTests
{
    private const float Q = GeneratedWorld.MeshMetres;

    // The Plains with everything that shares its ground: coal towns and camps beside its own fields, farms, towns and barns.
    private static readonly Lazy<GeneratedWorld.Grid> Plains = new(() => Solve("plains", Closed(Crowded("plains")), 1));

    private readonly ITestOutputHelper _out;

    public SharedForestTests(ITestOutputHelper output) => _out = output;

    /// <summary>On the Plains the forest keeps off every field, track, settlement, barn approach, coal town, camp, strip, rail and pad.</summary>
    [Fact]
    public void TheForestClearsWhatThePlainsHold()
    {
        var g = Plains.Value;
        Assert.True(g.Settlements.Select(s => s.Kind).Distinct().Count() >= 4, "the world holds too few kinds of settlement");
        Assert.Contains(g.Settlements, s => s.Kind == GeneratedSettlements.Barn);
        Assert.NotEmpty(g.CoalTowns);
        Assert.Contains(g.Camps, c => c.Strip == null);
        Assert.Contains(g.Camps, c => c.Strip != null);
        AssertClear(g);
    }

    /// <summary>The forest's cover thins the biome's own plants, which keep off camps and coal towns as in a world with none.
    /// A shelterbelt stands on the open fields and not in the closed forest.</summary>
    [Fact]
    public void ThePlantsAndBeltsGiveWayToTheForest()
    {
        var g = Plains.Value;
        var cover = ForestCover.Of(g)!;
        var mask = GeneratedWorld.DensityMask(g);
        foreach (var camp in g.Camps)
            Assert.Equal(0, mask.TexelAt(camp.Origin.X, camp.Origin.Y));
        var (closed, open) = (new List<byte>(), new List<byte>());
        for (float z = g.Centre.Y - 6000f; z < g.Centre.Y + 6000f; z += 96f)
        {
            for (float x = g.Centre.X - 6000f; x < g.Centre.X + 6000f; x += 96f)
            {
                var near = new[] { -32f, 0f, 32f }.SelectMany(a => new[] { -32f, 0f, 32f }.Select(b => cover.DensityAt(x + a, z + b))).ToList();
                if (near.Min() >= 1f)
                    closed.Add(mask.TexelAt(x, z));
                else if (near.Max() <= 0f)
                    open.Add(mask.TexelAt(x, z));
            }
        }
        Assert.True(closed.Count > 100 && open.Count(b => b > 0) > 100, $"{closed.Count} closed and {open.Count} open points");
        Assert.All(closed, b => Assert.Equal(0, b));
        var belts = GeneratedTrees.Place(g);
        Assert.NotEmpty(belts);
        Assert.All(belts.Where(t => !g.YardUnder(t.At.X, t.At.Z)), t => Assert.True(cover.DensityAt(t.At.X, t.At.Z) <= 0.5f, $"a belt tree at {t.At} stands in the forest"));
    }

    /// <summary>A forest keeps off the fields and tracks of a world with no camp, farm or coal town, which enter the taken ground for it.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void AForestAloneClearsTheSurveyGrid() => AssertClear(Solve("plains", Closed(BiomeProfile.Named("plains")!), 2));

    /// <summary>Seeds of the Plains, the desert and the islands hold the rules with every shared feature their ground can take.</summary>
    [Theory]
    [InlineData("plains")]
    [InlineData("desert")]
    [InlineData("islands")]
    [Trait("Tier", "Release")]
    public void ManySeedsClearTheirGround(string biome)
    {
        var profile = Closed(Crowded(biome));
        Parallel.For(1, 13, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed => AssertClear(Solve(biome, profile, seed)));
        if (biome == "desert")
            AssertClear(Solve(biome, profile, 2, coast: true));
    }

    /// <summary>On a desert settled as the Plains are, a cut-over lies along its slope and reaches no field, track or settlement.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void CutOversKeepOffASettledDesert()
    {
        var profile = Closed(Crowded("desert"));
        int cuts = 0;
        foreach (int seed in Enumerable.Range(1, 8))
        {
            var g = Solve("desert", profile, seed);
            var cover = ForestCover.Of(g)!;
            foreach (var cut in cover.CutOvers)
            {
                cuts++;
                string at = $"seed {seed}: the cut-over at {cut.Centre}";
                for (float z = -cut.Radii.X; z <= cut.Radii.X; z += 16f)
                {
                    for (float x = -cut.Radii.X; x <= cut.Radii.X; x += 16f)
                    {
                        var p = cut.Centre + new Vector2(x, z);
                        if (cover.CutAt(p.X, p.Y) > 0f)
                            Assert.False(FieldAt(g, p) || GeneratedSettlements.TrackNear(g, p, 4f) || g.Settlements.Any(s => s.Area.HasPoint(p)), $"{at} reaches {p}");
                    }
                }
                var fall = new Vector2(g.HeightAt(cut.Centre.X + 128f, cut.Centre.Y) - g.HeightAt(cut.Centre.X - 128f, cut.Centre.Y), g.HeightAt(cut.Centre.X, cut.Centre.Y + 128f) - g.HeightAt(cut.Centre.X, cut.Centre.Y - 128f));
                float across = MathF.Abs(Vector2.Right.Rotated(Mathf.DegToRad(cut.Heading)).Dot(fall.Normalized()));
                Assert.True(across < MathF.Sin(Mathf.DegToRad(21f)), $"{at} runs {across:0.00} down the slope");
            }
        }
        _out.WriteLine($"{cuts} cut-overs on 8 worlds");
        Assert.True(cuts > 5);
    }

    /// <summary>The crown colours and the share of dead trees hold where the world's middle stands bare.</summary>
    [Theory]
    [InlineData("plains")]
    [InlineData("desert")]
    [InlineData("islands")]
    [Trait("Tier", "Release")]
    public void TheCrownsKeepTheirSharesRoundABareMiddle(string biome)
    {
        var profile = Patchy(biome);
        int bare = 0;
        foreach (int seed in Enumerable.Range(1, 6))
        {
            var g = Solve(biome, profile, seed);
            var cover = ForestCover.Of(g)!;
            var found = new List<(float PerHa, Dictionary<string, float> Classes)>();
            for (int k = 0; k < 25; k++)
            {
                var (perHa, _, classes) = cover.Survey(g.Centre.X + (((k % 5) - 2) * 2000f), g.Centre.Y + (((k / 5) - 2) * 2000f), 1600f);
                found.Add((perHa, classes));
            }
            bare += found[12].PerHa < 1f ? 1 : 0;
            float total = found.Sum(f => f.PerHa), grey = found.Sum(f => f.PerHa * f.Classes.GetValueOrDefault("grey")) / total, green = found.Sum(f => f.PerHa * f.Classes.GetValueOrDefault("green")) / total;
            _out.WriteLine($"{biome} {seed}: {total / 25f:0} stems/ha, {found[12].PerHa:0} at the middle, grey {grey:P1}, green {green:P1}");
            Assert.InRange(grey, 0.02f, 0.1f);
            Assert.InRange(green, 0.45f, 0.7f);
        }
        _out.WriteLine($"{biome}: {bare} worlds bare in the middle");
    }

    // A biome with a forest that closes wherever it may stand: no floor lies low enough to open it.
    internal static BiomeProfile Closed(BiomeProfile p) => Forested(p, f => f with { OpenBelow = -1000f });

    // A biome with Appalachia's trees in patches a kilometre or two across, and on its slopes. With no rock face the rock's
    // edge is its 64 m quads', so a wide wobble breaks it up.
    internal static BiomeProfile Patchy(string biome) => Forested(Crowded(biome), f => f with { WoodlotMetres = 1600f, WoodlotShare = 0.5f, FencerowShare = 0f, RockWobble = 32f });

    // The shipped biome with Appalachia's camps on open ground. The Plains and the desert also take its coal towns, and the
    // desert the Plains' survey grid with its settlements and belts.
    internal static BiomeProfile Crowded(string biome)
    {
        var (a, w, p) = (ParallelRidgesTests.Profile, BiomeProfile.Named("plains")!, BiomeProfile.Named(biome)!);
        p = p with
        {
            Camps = a.Camps with { CampSearch = GeneratedCamps.OpenGround, HideoutSearch = GeneratedCamps.OpenGround },
            Farms = p.Farms with { Fringe = a.Farms.Fringe, FringeTexture = a.Farms.FringeTexture },
            Roads = a.Roads,
        };
        if (biome != "islands")
            p = p with { CoalTowns = a.CoalTowns, Grounds = p.Grounds with { Waste = a.Grounds.Yard } };
        if (biome == "plains")
            p = p with { Roads = a.Roads with { Texture = p.Fields.TrackEdge } };
        if (biome == "desert")
        {
            var g = w.Grounds;
            p = p with
            {
                Grounds = p.Grounds with { WheatRipe = g.WheatRipe, WheatYoung = g.WheatYoung, Fallow = g.Fallow, Stubble = g.Stubble, Scoured = g.Scoured, Yard = g.Yard },
                Fields = w.Fields,
                Settlements = w.Settlements,
                Trees = w.Trees,
                Roads = a.Roads with { Texture = w.Fields.TrackEdge },
            };
        }
        return p;
    }

    internal static GeneratedWorld.Grid Solve(string biome, BiomeProfile profile, int seed, bool coast = false) =>
        GeneratedWorld.Solve(SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, biome + ".json")), profile), seed, coast: coast)!;

    private static BiomeProfile Forested(BiomeProfile p, Func<BiomeProfile.ForestTune, BiomeProfile.ForestTune> tune)
    {
        var f = tune(ParallelRidgesTests.Profile.Forest);
        bool lined = p.Lines.RailShare > 0f;
        return BiomeProfile.Parse((p with { Forest = lined ? f : f with { CutsMin = 0, CutsMax = 0 } }).ToJson());
    }

    private static bool FieldAt(GeneratedWorld.Grid g, Vector2 p) =>
        g.FieldAt((int)MathF.Floor((p.X - g.Centre.X + g.HalfExtent) / Q), (int)MathF.Floor((p.Y - g.Centre.Y + g.HalfExtent) / Q)) != GeneratedWorld.Field.None;

    // Every tree in a square round each feature, and the mask the far canopy draws by, against that feature's own ground.
    private void AssertClear(GeneratedWorld.Grid g)
    {
        var cover = ForestCover.Of(g)!;
        var t = g.Profile.Forest;
        var rail = g.Lines?.Rail;
        string world = $"{g.Profile.Biome} {g.Seed}";
        var squares = new List<Vector2>();
        void Along(Vector2 a, Vector2 b)
        {
            int n = Math.Max(1, (int)MathF.Ceiling(a.DistanceTo(b) / 128f));
            squares.AddRange(Enumerable.Range(0, n + 1).Select(k => a.Lerp(b, (float)k / n)));
        }
        foreach (var s in g.Settlements)
            Along(s.Centre - (s.Front * 0.5f * s.Area.Size), s.Centre + (s.Front * 0.5f * s.Area.Size));
        foreach (var town in g.CoalTowns)
            squares.AddRange(town.Models.Select(m => new Vector2(m.Position.X, m.Position.Z)).Concat(town.Heaps.SelectMany(h => new[] { h.A, h.B })));
        foreach (var camp in g.Camps)
        {
            squares.AddRange(camp.Plots.Select(p => p.Middle).Append(camp.Origin));
            if (camp.Strip is { } strip)
            {
                var (a, b) = (new Vector2(strip.A.X, strip.A.Z), new Vector2(strip.B.X, strip.B.Z));
                Along(a - (strip.Along * camp.Overrun), b + (strip.Along * camp.Overrun));
                squares.Add(new Vector2(strip.Parking.X, strip.Parking.Z));
            }
        }
        squares.AddRange(g.Pads.Select(p => new Vector2(p.Position.X, p.Position.Z)));
        squares.AddRange(g.Landmarks.Select(p => new Vector2(p.Position.X, p.Position.Z)));
        squares.AddRange(g.Objects.Select(o => new Vector2(o.Position.X, o.Position.Z)));
        if (rail != null)
            squares.AddRange(rail.Line.Points.Where((_, k) => k % 60 == 0).Select(p => p.At));
        // Fields, tracks, washes, beach and paving lie all over, so a lattice finds them.
        int wide = (int)(g.HalfExtent / 900f);
        for (int k = 0; k < wide * wide * 4; k++)
            squares.Add(g.Centre + (new Vector2((k % (2 * wide)) - wide + 0.5f, (k / (2 * wide)) - wide + 0.5f) * 900f));
        squares = squares.DistinctBy(p => ((int)(p.X / 64f), (int)(p.Y / 64f))).ToList();

        var near = new List<GeneratedWorld.PlacedObject>();
        void Ground(Vector2 p, string what)
        {
            int qx = (int)MathF.Floor((p.X - g.Centre.X + g.HalfExtent) / Q), qz = (int)MathF.Floor((p.Y - g.Centre.Y + g.HalfExtent) / Q);
            string at = $"{world}: {what} at ({p.X:0},{p.Y:0})";
            Assert.True(g.FieldAt(qx, qz) == GeneratedWorld.Field.None, $"{at} stands in a field");
            Assert.False(GeneratedSettlements.TrackNear(g, p, 4f), $"{at} stands on a survey track");
            Assert.False(g.WaterAt(p.X, p.Y) || g.Bed(p.X, p.Y) > 0f || (g.Lines?.OnBed(p.X, p.Y) ?? false), $"{at} stands in water or a wash");
            Assert.False(g.PavedNear(p.X, p.Y, 20f), $"{at} stands by paving");
            Assert.True(g.HeightAt(p.X, p.Y) > g.Profile.BeachTop, $"{at} stands on the beach");
            Assert.False(g.Profile.Reefs.Metres > 0f && g.LagoonIsletAt(p.X, p.Y), $"{at} stands on a lagoon's islet");
            foreach (var s in g.Settlements)
                Assert.False(s.Area.Grow(5f).HasPoint(p), $"{at} stands in the ground of a {s.Kind}");
            foreach (var town in g.CoalTowns)
                Assert.False(town.Bounds.HasPoint(p) && town.Distance(p) < 5f, $"{at} stands in a coal town");
            foreach (var camp in g.Camps.Where(c => c.Reach.HasPoint(p)))
            {
                Assert.False(camp.Distance(p) < 3f, $"{at} stands at a {camp.Kind}'s buildings");
                Assert.False(camp.Strip is { } strip && strip.Outside(p, camp.Overrun) < 5f, $"{at} stands on a strip or its departure run");
            }
            Assert.False(g.PlotAt(p.X, p.Y) is { Crop: not GeneratedFarms.Crop.Hedge }, $"{at} stands on a camp's or a farm's ground");
            Assert.False(rail?.Nearest(p.X, p.Y, rail.HalfWidth + t.RailClear) is { } r && !rail.Tunnels.Any(s => r.Point.Along >= s.From && r.Point.Along <= s.To), $"{at} stands by the rail");
            Assert.False(g.Pads.Any(pad => new Vector2(pad.Position.X, pad.Position.Z).DistanceTo(p) < 1.15f * pad.Radius), $"{at} stands on a pad");
            Assert.False(g.Landmarks.Any(c => new Vector2(c.Position.X, c.Position.Z).DistanceTo(p) < c.PadRadius), $"{at} stands on a cone's pad");
            foreach (var o in near)
                Assert.False(new Vector2(o.Position.X - p.X, o.Position.Z - p.Y).LengthSquared() < o.Radius * o.Radius, $"{at} stands in {o.Name}");
        }

        int trees = 0, closed = 0;
        foreach (var at in squares)
        {
            near = g.Objects.Where(o => new Vector2(o.Position.X, o.Position.Z).DistanceTo(at) < o.Radius + 91f).ToList();
            foreach (var (_, _, tree) in cover.TreesIn(at.X - 64f, at.Y - 64f, 128f))
            {
                trees++;
                Ground(new Vector2(tree.At.X, tree.At.Z), tree.Growth.ToString());
            }
            for (int k = 0; k < 16; k++)
            {
                var p = at + new Vector2(((k % 4) - 1.5f) * 32f, ((k / 4) - 1.5f) * 32f);
                if (cover.DensityAt(p.X, p.Y) <= 0f)
                    continue;
                closed++;
                Ground(p, "the canopy");
            }
        }
        _out.WriteLine($"{world}: {trees} trees and {closed} canopy points on {squares.Count} squares, {cover.CutOvers.Count} cut-overs");
        Assert.True(trees > 3000, $"{world}: only {trees} trees were checked");
    }
}
