using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Vegetation;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>Shipped biomes with other biomes' features switched on, one solved world of each mix for every test class, and
/// the ground each feature takes. None is a profile file, where <see cref="BiomeProfile.Known"/> would offer it.</summary>
internal static class MixedBiomes
{
    /// <summary>The Plains with stone farmsteads along the rail and section lines, corn and hay, and a forest in patches.</summary>
    internal static readonly Lazy<GeneratedWorld.Grid> Plains = new(() => Solve("plains", PlainsMix(), 12));

    /// <summary>The desert with everything that shares its ground: coal towns, lumber camps, hideouts and the Plains' survey
    /// grid. Its forest closes wherever it may stand, so each clearing is the work of its own rule.</summary>
    internal static readonly Lazy<GeneratedWorld.Grid> Desert = new(() => Solve("desert", Closed(Crowded("desert")), 2));

    /// <summary>The mask the <see cref="Desert"/>'s own plants grow by, and its belts and yard trees.</summary>
    internal static readonly Lazy<(VegetationMask Mask, List<GeneratedTrees.Tree> Trees)> DesertPlants = new(() => Plants(Desert.Value));

    /// <summary>The islands with stone farmsteads along section lines, and hideouts.</summary>
    internal static readonly Lazy<GeneratedWorld.Grid> Islands = new(() => Solve("islands", IslandsMix(), 7));

    private const float Q = GeneratedWorld.MeshMetres;

    /// <summary>Appalachia's camps, each kind on open ground.</summary>
    internal static BiomeProfile.CampTune OpenCamps =>
        ParallelRidgesTests.Profile.Camps with { CampSearch = GeneratedCamps.OpenGround, HideoutSearch = GeneratedCamps.OpenGround };

    // The islands' hills need a deeper cut and a steeper strip, and their small land less room between neighbours.
    internal static BiomeProfile.CampTune IslandCamps => OpenCamps with { StripCut = 25f, StripGrade = 0.03f, HideoutKeep = 900f };

    internal static (VegetationMask Mask, List<GeneratedTrees.Tree> Trees) Plants(GeneratedWorld.Grid g) => (GeneratedWorld.DensityMask(g), GeneratedTrees.Place(g));

    internal static BiomeProfile PlainsMix()
    {
        var p = Farmed("rails", "section_lines");
        return Patched(p with { Farms = p.Farms with { Fences = true } });
    }

    internal static BiomeProfile IslandsMix()
    {
        var (a, p) = (ParallelRidgesTests.Profile, BiomeProfile.Named("islands")!);
        p = Surveyed(p);
        return BiomeProfile.Parse((p with
        {
            Grounds = p.Grounds with { Corn = a.Grounds.Corn, Hay = a.Grounds.Hay },
            Fields = p.Fields with { PastureShare = 0.5, WheatShare = 0.15, CornShare = 0.35, HayShare = 0.3 },
            Settlements = BiomeProfile.Named("islands")!.Settlements,
            Trees = BiomeProfile.Named("islands")!.Trees,
            Farms = a.Farms with { Lines = new[] { "section_lines" }, Reach = 400f, Fences = true },
            Camps = IslandCamps with { CampSearch = string.Empty, CampKits = new Dictionary<string, double>(), CampsMin = 0, CampsMax = 0 },
            Roads = a.Roads,
        }).ToJson());
    }

    // The desert with the Plains' survey grid, breaks, river and rail. Its hills leave few level sites, so towns stand on steeper ones.
    internal static BiomeProfile RiverMix()
    {
        var (w, p) = (BiomeProfile.Named("plains")!, BiomeProfile.Named("desert")!);
        return BiomeProfile.Parse((Surveyed(p) with
        {
            Breaks = w.Breaks with { SeedShare = 1 },
            Lines = w.Lines,
            Roads = w.Roads,
            Settlements = w.Settlements with { TownsMin = 5, TownsMax = 6, TownSlope = 0.1f },
        }).ToJson());
    }

    // The Plains with Appalachia's valley farms along `lines`, half its quarter sections left to them. The
    // sections are larger and the blocks shallower, so the world holds few enough plots to check.
    internal static BiomeProfile Farmed(params string[] lines)
    {
        var (a, p) = (ParallelRidgesTests.Profile, BiomeProfile.Named("plains")!);
        return BiomeProfile.Parse((p with
        {
            Grounds = p.Grounds with { Corn = a.Grounds.Corn, Hay = a.Grounds.Hay },
            Fields = p.Fields with { SectionMetres = 4800f, PastureShare = 0.5, WheatShare = 0.3, CornShare = 0.2, HayShare = 0.2 },
            Farms = a.Farms with { Lines = lines, Reach = 250f },
            Roads = a.Roads,
        }).ToJson());
    }

    // The shipped biome with Appalachia's camps on open ground. The Plains and the desert also take its coal towns. The
    // desert takes the Plains' survey grid, its belts in three trees named for it.
    internal static BiomeProfile Crowded(string biome)
    {
        var (a, p) = (ParallelRidgesTests.Profile, BiomeProfile.Named(biome)!);
        BiomeProfile.TreeLook Tree(string folder, string model, float width) => new() { Folder = folder, Model = model, Far = model + "_far", Width = width };
        p = p with
        {
            Camps = biome == "islands" ? IslandCamps : OpenCamps,
            Farms = p.Farms with { Fringe = a.Farms.Fringe, FringeTexture = a.Farms.FringeTexture },
            Roads = a.Roads,
        };
        if (biome != "islands")
            p = p with { CoalTowns = a.CoalTowns, Grounds = p.Grounds with { Waste = a.Grounds.Waste } };
        if (biome == "desert")
        {
            p = Surveyed(p);
            p = p with { Trees = p.Trees with { MiddleTree = Tree("APPALACHIA", "pine", 9f), OuterTree = Tree("APPALACHIA", "hemlock", 7f), DeadTree = Tree("PLAINS", "deadtree", 6f) } };
        }
        return p;
    }

    // A biome with a forest that closes wherever it may stand: no floor lies low enough to open it.
    internal static BiomeProfile Closed(BiomeProfile p) => Forested(p, f => f with { OpenBelow = -1000f });

    // A biome with Appalachia's trees in patches a kilometre or two across, and on its slopes. With no rock face the rock's
    // edge is its 64 m quads', so a wide wobble breaks it up.
    internal static BiomeProfile Patched(BiomeProfile p) => Forested(p, f => f with { WoodlotMetres = 1600f, WoodlotShare = 0.5f, FencerowShare = 0f, RockWobble = 32f });

    internal static SeamTiles Tiles(string biome, BiomeProfile profile) => SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, biome + ".json")), profile);

    /// <summary>A biome's shipped tiles laying no set piece, for a test that names what one seed's world holds without them.</summary>
    internal static SeamTiles Pieceless(string biome)
    {
        var p = BiomeProfile.Named(biome)!;
        return Tiles(biome, p with { SetPieces = p.SetPieces with { DamShare = 0, HarbourShare = 0, FortShare = 0, RuinShare = 0 } });
    }

    internal static GeneratedWorld.Grid Solve(string biome, BiomeProfile profile, int seed, bool coast = false) =>
        GeneratedWorld.Solve(Tiles(biome, profile), seed, coast: coast)!;

    internal static IEnumerable<(int X, int Z, Rect2 Box)> Quads(GeneratedWorld.Grid g)
    {
        float x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        for (int k = 0; k < g.Quads * g.Quads; k++)
            yield return (k % g.Quads, k / g.Quads, new Rect2(x0 + (k % g.Quads * Q), z0 + (k / g.Quads * Q), Q, Q));
    }

    internal static IEnumerable<Vector2> Lattice(Rect2 box, float step)
    {
        for (float z = box.Position.Y; z <= box.End.Y; z += step)
        {
            for (float x = box.Position.X; x <= box.End.X; x += step)
                yield return new Vector2(x, z);
        }
    }

    internal static List<(Vector2 At, float Foot)> Feet(GeneratedWorld.Grid g) =>
        g.Mesas.Append(g.Butte ?? default).Select(b => (new Vector2(b.X, b.Z), b.Foot)).Concat(g.Landmarks.Select(l => (new Vector2(l.Position.X, l.Position.Z), l.Radius))).ToList();

    internal static GeneratedFarms.Plot Plot(Rect2 b, GeneratedFarms.Crop crop = GeneratedFarms.Crop.Yard) =>
        Plot(crop, b.Position, new Vector2(b.End.X, b.Position.Y), b.End, new Vector2(b.Position.X, b.End.Y));

    /// <summary>No two features share ground. They are settlements, coal towns, camps and farms with their roads, a
    /// hideout's quiet ground, and the survey's fields and tracks. Roads may meet each other and run into a coal town. A
    /// settlement clears the survey fields it stands on, and a quiet ground may lie on a set piece, whose hills its approach clears. At least <paramref name="least"/> pairs lie near each other.</summary>
    internal static void AssertApart(GeneratedWorld.Grid g, ITestOutputHelper output, int least)
    {
        var all = Grounds(g);
        int near = 0;
        var found = new List<string>();
        for (int i = 0; i < all.Count; i++)
        {
            var (kind, owner, a) = all[i];
            // The survey's grounds stand last, and are not asked about each other.
            if (kind == "survey")
                break;
            var reach = a.Bounds.Grow(100f);
            bool road = a.Crop == GeneratedFarms.Crop.Lane;
            for (int j = i + 1; j < all.Count; j++)
            {
                var (other, whose, b) = all[j];
                if (!b.Bounds.Intersects(reach) || ReferenceEquals(owner, whose) || (kind == "farm" && other == "farm"))
                    continue;
                bool way = b.Crop == GeneratedFarms.Crop.Lane;
                if ((kind == "quiet ground" && (other == "survey" || other == "set piece")) || (kind == "settlement" && other == "survey") || (road && other != "survey" && way) || (kind == "coal town" && way && other != "survey"))
                    continue;
                near++;
                if (GeneratedFarms.Overlap(a, b))
                    found.Add($"the {kind}'s {a.Crop} at {a.Middle} on the {other}'s {b.Crop} at {b.Middle}");
            }
        }
        output.WriteLine($"{g.Profile.Biome} {g.Seed}: {string.Join(", ", all.GroupBy(x => x.Kind).Select(k => $"{k.Count()} {k.Key}"))} plots, {near} pairs within 100 m");
        Assert.True(near >= least, $"{near} pairs lie near each other");
        Assert.True(found.Count == 0, $"{g.Profile.Biome} {g.Seed}, {found.Count}: {string.Join("; ", found.Take(8))}");
    }

    private static GeneratedFarms.Plot Plot(GeneratedFarms.Crop crop, params Vector2[] corners) => GeneratedFarms.Plot.Of(corners, crop, Colors.White, Vector2.Right);

    // Every feature's plots with the feature they belong to, the survey's last. A coal town is its buildings' footprints and
    // its heaps' feet; a farm's plots the Grid lists for a camp are the camp's.
    private static List<(string Kind, object Owner, GeneratedFarms.Plot Plot)> Grounds(GeneratedWorld.Grid g)
    {
        var all = new List<(string Kind, object Owner, GeneratedFarms.Plot Plot)>();
        all.AddRange(g.Camps.Where(c => c.Quiet != null).Select(c => ("quiet ground", (object)c, c.Quiet!)));
        all.AddRange(g.Settlements.Select(s => ("settlement", (object)s, Plot(s.Area))));
        all.AddRange(g.SetPieces.Select(p => ("set piece", (object)p, Plot(p.Box))));
        foreach (var town in g.CoalTowns)
        {
            Vector2 World(float u, float v) => town.Origin + (town.Along * u) + (town.Up * v);
            foreach (var b in town.Models.Select(m => GeneratedCoalTownsTests.Box(town, m)))
                all.Add(("coal town", town, Plot(GeneratedFarms.Crop.Yard, World(b.Position.X, b.Position.Y), World(b.End.X, b.Position.Y), World(b.End.X, b.End.Y), World(b.Position.X, b.End.Y))));
            foreach (var h in town.Heaps)
            {
                // A ridge's foot is round its crest line, a cone's round its one point.
                var along = h.A == h.B ? Vector2.Right : (h.B - h.A).Normalized();
                all.Add(("coal town", town, Plot(GeneratedFarms.Crop.Yard, Enumerable.Range(0, 16).Select(k => (k < 8 ? h.B : h.A) + (along.Rotated((k - 3.5f) * MathF.PI / 8f) * h.Radius)).ToArray())));
            }
        }
        foreach (var c in g.Camps)
            all.AddRange(c.Plots.Select(p => ("camp", (object)c, p)));
        var camps = g.Camps.SelectMany(c => c.Plots).ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var f in g.Farms)
        {
            object owner = (object?)g.Camps.FirstOrDefault(c => c.Origin == f.Origin) ?? f;
            all.AddRange(f.Plots.Where(p => !camps.Contains(p)).Select(p => ("farm", owner, p)));
        }
        foreach (var (qx, qz, box) in Quads(g))
        {
            if (g.FieldAt(qx, qz) != GeneratedWorld.Field.None)
                all.Add(("survey", g, Plot(box, GeneratedFarms.Crop.Stubble)));
            if (g.TrackAt(qx, qz, 1, 0))
                all.Add(("survey", g, Plot(new Rect2(box.End.X - 3f, box.Position.Y, 6f, box.Size.Y), GeneratedFarms.Crop.Lane)));
            if (g.TrackAt(qx, qz, 0, 1))
                all.Add(("survey", g, Plot(new Rect2(box.Position.X, box.End.Y - 3f, box.Size.X, 6f), GeneratedFarms.Crop.Lane)));
        }
        return all;
    }

    // A biome with the Plains' survey grid, settlements and belts.
    private static BiomeProfile Surveyed(BiomeProfile p)
    {
        var w = BiomeProfile.Named("plains")!;
        var g = w.Grounds;
        return p with
        {
            Grounds = p.Grounds with { WheatRipe = g.WheatRipe, WheatYoung = g.WheatYoung, Fallow = g.Fallow, Stubble = g.Stubble, Scoured = g.Scoured, Yard = g.Yard },
            Fields = w.Fields,
            Settlements = w.Settlements,
            Trees = w.Trees,
        };
    }

    private static BiomeProfile Forested(BiomeProfile p, Func<BiomeProfile.ForestTune, BiomeProfile.ForestTune> tune)
    {
        var f = tune(ParallelRidgesTests.Profile.Forest);
        bool lined = p.Lines.RailShare > 0f;
        return BiomeProfile.Parse((p with { Forest = lined ? f : f with { CutsMin = 0, CutsMax = 0 } }).ToJson());
    }
}
