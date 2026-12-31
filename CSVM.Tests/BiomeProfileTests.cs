using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Effects;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Vegetation;
using CSVM.Session.World;
using CSVM.Spec;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The shipped biome profiles (<see cref="BiomeProfile"/>), read from the repo. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class BiomeProfileTests
{
    private static string DesertPath => Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "desert_profile.json");

    /// <summary>The desert's profile is the desert over C2, and every texture and edge it names is a shipped ground picture.</summary>
    [Fact]
    public void TheDesertNamesItsShippedGrounds()
    {
        var desert = BiomeProfile.Load(DesertPath);
        Assert.Equal(("desert", "C2"), (desert.Biome, desert.Chapter));
        var g = desert.Grounds;
        foreach (var name in new[] { g.Sand, g.Scrub, g.Rock, g.Paved, g.Beach }.SelectMany(k => new[] { k.Texture, k.Edge }).OfType<string>())
        {
            Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_ground", name + ".png.bin")), $"no ground picture {name}");
        }
    }

    /// <summary>Every number in the shipped profile reads as the float its text names, as a C# literal of that text would.</summary>
    [Fact]
    public void EveryNumberReadsAsItsLiteral()
    {
        int numbers = 0;
        void Walk(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Number)
            {
                Assert.Equal(float.Parse(e.GetRawText(), CultureInfo.InvariantCulture), e.GetSingle());
                numbers++;
            }

            foreach (var child in e.ValueKind == JsonValueKind.Object ? e.EnumerateObject().Select(p => p.Value)
                : e.ValueKind == JsonValueKind.Array ? e.EnumerateArray() : Enumerable.Empty<JsonElement>())
            {
                Walk(child);
            }
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(DesertPath));
        Walk(doc.RootElement);
        Assert.True(numbers > 50, $"only {numbers} numbers");
    }

    /// <summary>A profile missing a value, naming an unknown one, or leaving out a ground name the code reads is refused. So
    /// are sea layouts that are none, unknown or listed twice, and an island count range below one or upside down.</summary>
    [Fact]
    public void AnIncompleteOrMisspeltProfileIsRefused()
    {
        string json = File.ReadAllText(DesertPath);
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace("\"beach_top\": 20,", string.Empty)));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace("\"beach_top\": 20,", "\"beach_tops\": 20,")));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace(", \"edge\": \"desert_scrub_edge\"", string.Empty)));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace("[0.18, 0.30, 0.34]", "[0.18, 0.30]")));
        // A survey grid with no field grounds named.
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace("\"seed_share\": 0, \"section_metres\"", "\"seed_share\": 1, \"section_metres\"")));
        // A town road with no survey grid under it.
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace("\"town_road\": \"\"", "\"town_road\": \"gravel_road\"")));
        // Ways through the breaks with no survey lines to follow.
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace("\"crossing_share\": 0", "\"crossing_share\": 0.5")));
        const string layouts = "[\"landlocked\", \"coast\"]";
        Assert.Equal(new[] { BiomeProfile.Landlocked, BiomeProfile.Coast }, BiomeProfile.Parse(json).Sea.Layouts);
        foreach (var bad in new[] { "[]", "[\"landlocked\", \"coastal\"]", "[\"coast\", \"coast\"]" })
        {
            Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace(layouts, bad)));
        }
        Assert.Equal(BiomeProfile.Archipelago, BiomeProfile.Parse(json.Replace(layouts, "[\"archipelago\"]")).Sea.Layouts[0]);
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace("\"islands_min\": 3", "\"islands_min\": 0")));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace("\"islands_max\": 5", "\"islands_max\": 2")));
    }

    /// <summary>A kit no table of its group holds is refused with the profile, the group and the name, another group's kit
    /// too. So is a share of none, and a group that lays its feature from no kit.</summary>
    [Theory]
    [InlineData("\"tent_camp\": 1", "\"tent_cmap\": 1", "settlements.base_kits", "'tent_cmap'")]
    [InlineData("\"farm_kits\": { ", "\"farm_kits\": { \"farmstead\": 1, ", "settlements.farm_kits", "'farmstead'")]
    [InlineData("\"hideout_kits\": {}", "\"hideout_kits\": { \"lumber_camp\": 1 }", "camps.hideout_kits", "'lumber_camp'")]
    [InlineData("\"grain_town\": 1", "\"grain_town\": 0", "settlements.town_kits", "share")]
    [InlineData("{ \"fly_through_barn\": 1 }", "{}", "settlements.barn_kits", "names one")]
    public void AnUnknownKitIsRefused(string was, string now, string group, string says)
    {
        string json = File.ReadAllText(Path.Combine(BiomeProfile.Folder, "plains_profile.json"));
        Assert.Contains(was, json);
        string refused = Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace(was, now))).Message;
        Assert.All(new[] { "plains", group, says }, part => Assert.Contains(part, refused));
    }

    /// <summary>Farms follow lines a world of their profile can hold. A kind no table holds, one the profile rules out, one
    /// named twice and farms with none are refused, with the profile and the key.</summary>
    [Theory]
    [InlineData("appalachia", "valley_floor", "'valley_floor'")]
    [InlineData("appalachia", "section_lines", "survey grid")]
    [InlineData("plains", "valley_floors", "parallel ridges")]
    [InlineData("plains", "rivers", "river route")]
    [InlineData("islands", "rails", "rail share")]
    [InlineData("appalachia", "rails rails", "once")]
    [InlineData("appalachia", "", "at least one")]
    public void FarmLinesAWorldCannotHoldAreRefused(string biome, string kinds, string says)
    {
        var p = BiomeProfile.Named(biome)!;
        string Json(string lines) => (p with { Farms = p.Farms with { Lines = lines.Split(' ', StringSplitOptions.RemoveEmptyEntries) } }).ToJson();
        string refused = Assert.Throws<JsonException>(() => BiomeProfile.Parse(Json(kinds))).Message;
        Assert.All(new[] { biome, "farms.lines", says }, part => Assert.Contains(part, refused));
        BiomeProfile.Parse(Json(biome switch { "appalachia" => "valley_floors rivers rails", "plains" => "rails section_lines", _ => string.Empty }));
    }

    /// <summary>A river runs down ridges or breaks, and any other source is refused, with the profile and the key. So are
    /// breaks the profile never cuts, or beside a rail that follows a river.</summary>
    [Fact]
    public void ARiverAWorldCannotHoldIsRefused()
    {
        var p = BiomeProfile.Named("plains")!;
        foreach (var bad in new[]
        {
            p with { Breaks = p.Breaks with { SeedShare = 0 } },
            p with { Lines = p.Lines with { RailRoute = BiomeProfile.LineTune.RiverRoute } },
            p with { Lines = p.Lines with { RiverSource = "gullies" } },
        })
        {
            string refused = Assert.Throws<JsonException>(() => BiomeProfile.Parse(bad.ToJson())).Message;
            Assert.All(new[] { "plains", "lines.river_source" }, part => Assert.Contains(part, refused));
        }
    }

    /// <summary>Coal towns with no rail, no siding or no waste ground of their own are refused, with the profile and the key. So
    /// are settlements and section-line belts with no survey grid, and trees whose role names no model.</summary>
    [Fact]
    public void TownsAndBeltsAWorldCannotHoldAreRefused()
    {
        var (a, p) = (BiomeProfile.Named("appalachia")!, BiomeProfile.Named("plains")!);
        var coal = p with { CoalTowns = a.CoalTowns, Grounds = p.Grounds with { Waste = a.Grounds.Waste } };
        BiomeProfile.Parse(coal.ToJson());
        foreach (var (bad, key, says) in new (BiomeProfile, string, string)[]
        {
            (coal with { Lines = coal.Lines with { RailShare = 0f } }, "coal_towns.towns_max", "rail share"),
            (coal with { Lines = coal.Lines with { SeedShare = 0f } }, "coal_towns.towns_max", "rail share"),
            (coal with { Lines = coal.Lines with { SidingsMin = 0, SidingsMax = 0 } }, "coal_towns.towns_max", "lines.sidings_max"),
            (coal with { Grounds = p.Grounds }, "coal_towns.towns_max", "grounds.waste"),
            (a with { Grounds = a.Grounds with { Yard = null, Waste = null } }, "coal_towns.towns_max", "grounds.waste"),
            (a with { Farms = a.Farms with { YardTexture = string.Empty }, Grounds = a.Grounds with { Waste = null } }, "coal_towns.towns_max", "grounds.waste"),
            (a with { Settlements = p.Settlements }, "settlements", "fields.seed_share"),
            (a with { Trees = p.Trees }, "trees.belt_share", "fields.seed_share"),
            (p with { Trees = p.Trees with { MiddleTree = null } }, "trees.middle_tree", "model"),
            (p with { Trees = p.Trees with { OuterTree = null } }, "trees.outer_tree", "model"),
            (p with { Trees = p.Trees with { DeadTree = null } }, "trees.dead_tree", "model"),
            (p with { Trees = p.Trees with { OuterTree = p.Trees.OuterTree! with { Model = string.Empty } } }, "trees.outer_tree", "model"),
            (p with { Trees = p.Trees with { MiddleTree = p.Trees.MiddleTree! with { Width = 0f } } }, "trees.middle_tree", "width"),
        })
        {
            string refused = Assert.Throws<JsonException>(() => BiomeProfile.Parse(bad.ToJson())).Message;
            Assert.All(new[] { bad.Biome, key, says }, part => Assert.Contains(part, refused));
        }
        // What a count leaves out needs no name: one row stands no outer tree, and trees in valley yards need no survey grid.
        BiomeProfile.Parse((p with { Trees = p.Trees with { RowsMin = 1, RowsMax = 1, OuterTree = null, DeadMin = 0, DeadMax = 0, DeadTree = null } }).ToJson());
        BiomeProfile.Parse((a with { Trees = p.Trees with { BeltShare = 0 } }).ToJson());
    }

    /// <summary>A harbour with no tile, no yard ground or no sea is refused, with the key.</summary>
    [Fact]
    public void AHarbourAWorldCannotHoldIsRefused()
    {
        var p = BiomeProfile.Named("islands")!;
        foreach (var bad in new[]
        {
            p with { SetPieces = p.SetPieces with { HarbourTiles = Array.Empty<string>() } },
            p with { Grounds = p.Grounds with { Yard = null } },
            p with { Sea = p.Sea with { Layouts = new[] { BiomeProfile.Landlocked } } },
        })
        {
            Assert.Contains("set_pieces.harbour_share", Assert.Throws<JsonException>(() => BiomeProfile.Parse(bad.ToJson())).Message);
        }
    }

    /// <summary>A fort with no yard ground to stand on is refused, with the key.</summary>
    [Fact]
    public void AFortWithNoYardGroundIsRefused()
    {
        var p = BiomeProfile.Named("desert")!;
        var bad = p with { Grounds = p.Grounds with { Yard = null }, SetPieces = p.SetPieces with { HarbourShare = 0 } };
        Assert.Contains("set_pieces.fort_share", Assert.Throws<JsonException>(() => BiomeProfile.Parse(bad.ToJson())).Message);
    }

    /// <summary>A ruin's share with no ruin of that name is refused, with the key.</summary>
    [Fact]
    public void AnUnknownRuinIsRefused()
    {
        var p = BiomeProfile.Named("desert")!;
        var bad = p with { SetPieces = p.SetPieces with { Ruin = "castle" } };
        Assert.Contains("set_pieces.ruin_share", Assert.Throws<JsonException>(() => BiomeProfile.Parse(bad.ToJson())).Message);
    }

    /// <summary>A forest with no tree set, no floor picture or a length that divides at 0 is refused, with the profile and the
    /// key. So are cut-overs with no line to lie by. A profile that lays none may leave them all out.</summary>
    [Fact]
    public void AForestAWorldCannotHoldIsRefused()
    {
        var (a, p) = (BiomeProfile.Named("appalachia")!, BiomeProfile.Named("plains")!);
        var wooded = p with { Forest = a.Forest };
        BiomeProfile.Parse(wooded.ToJson());
        foreach (var (bad, key, says) in new (BiomeProfile, string, string)[]
        {
            (wooded with { Forest = a.Forest with { Models = string.Empty } }, "forest.models", "no tree set"),
            (wooded with { Forest = a.Forest with { Floor = string.Empty } }, "forest.floor", "no picture"),
            (wooded with { Forest = a.Forest with { Spacing = 0f } }, "forest.spacing", "above 0"),
            (wooded with { Forest = a.Forest with { PatchMetres = Array.Empty<float>() } }, "forest.patch_metres", "above 0"),
            (wooded with { Forest = a.Forest with { FencerowAlong = 0f } }, "forest.fencerow_along", "above 0"),
            (wooded with { Forest = a.Forest with { SheetMetres = p.Forest.SheetMetres } }, "forest.sheet_metres", "past 0"),
            (wooded with { Lines = p.Lines with { RailShare = 0f } }, "forest.cuts_max", "rail share"),
        })
        {
            string refused = Assert.Throws<JsonException>(() => BiomeProfile.Parse(bad.ToJson())).Message;
            Assert.All(new[] { "plains", key, says }, part => Assert.Contains(part, refused));
        }
        // With no fencerow to lay its lengths are not read, and with no cut-over the forest needs no line.
        BiomeProfile.Parse((p with { Lines = p.Lines with { RailShare = 0f }, Forest = a.Forest with { CutsMin = 0, CutsMax = 0, FencerowShare = 0f, FencerowAlong = 0f } }).ToJson());
        Assert.All(BiomeProfile.Known.Select(b => BiomeProfile.Named(b)!.Forest).Where(f => f.SeedShare > 0f), f =>
            Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_ground", f.Floor + ".png.bin")), $"no {f.Floor}"));
    }

    /// <summary>Every tree a shipped profile names has its near model and its far stand-in.</summary>
    [Fact]
    public void EveryNamedTreeHasItsModels()
    {
        var looks = BiomeProfile.Known.SelectMany(b => GeneratedTrees.Named(BiomeProfile.Named(b)!.Trees)).OfType<BiomeProfile.TreeLook>().ToList();
        Assert.Equal(3, looks.Count);
        Assert.All(looks.SelectMany(l => new[] { (l.Folder, File: l.Model), (l.Folder, File: l.Far) }), f =>
            Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "CSVM", "data", "vegetation_models", f.Folder, f.File + ".glb.bin")), $"no {f}"));
    }

    /// <summary>An unknown search for a camp's ground, a missing one and one the profile's worlds can never hold are refused. The
    /// message names the profile, the key and what is missing. Open ground is taken in every biome.</summary>
    [Theory]
    [InlineData("plains", "camps.camp_search", "cut_overs", "closed forest")]
    [InlineData("plains", "camps.hideout_search", "valley_floors", "parallel ridges")]
    [InlineData("appalachia", "camps.camp_search", "valley_floors", "cut_overs, open_ground")]
    [InlineData("appalachia", "camps.hideout_search", "", "valley_floors, open_ground")]
    public void ACampSearchAWorldCannotHoldIsRefused(string biome, string key, string search, string says)
    {
        var p = BiomeProfile.Named(biome)!;
        string Json(string s) => (p with { Camps = key.EndsWith("camp_search", StringComparison.Ordinal) ? p.Camps with { CampSearch = s } : p.Camps with { HideoutSearch = s } }).ToJson();
        string refused = Assert.Throws<JsonException>(() => BiomeProfile.Parse(Json(search))).Message;
        Assert.All(new[] { biome, key, says }, part => Assert.Contains(part, refused));
        BiomeProfile.Parse(Json(GeneratedCamps.OpenGround));
    }

    /// <summary>A ground naming a cover adds a cards-only pick on the texture its quads carry, with its height and keep.
    /// It comes ahead of the chapter's own picks. The desert names none, and a cover that is not a cover kind is refused.</summary>
    [Fact]
    public void AGroundsCoverBecomesAPickOnItsTexture()
    {
        var plains = BiomeProfile.Named("plains")!;
        var picks = GeneratedWorld.CoverPicks(plains);
        Assert.Equal(new CoverPick("terpat04.tif", GroundCover.Cover.Grass, CardsOnly: true, Height: 0.7f, Keep: 0.6f), picks.Single(p => p.Texture == "terpat04.tif"));
        Assert.Equal(new CoverPick("field_wheat_ripe.tif", GroundCover.Cover.Wheat, CardsOnly: true, Height: 0.8f), picks.Single(p => p.Texture == "field_wheat_ripe.tif"));
        Assert.DoesNotContain(picks, p => p.Texture.StartsWith("field_fallow", StringComparison.Ordinal) || p.Texture.StartsWith("plains_scoured", StringComparison.Ordinal));
        var chapter = new VegetationEntry { Cover = new[] { new CoverPick("field_wheat_ripe.tif", GroundCover.Cover.Grass) } };
        Assert.Equal(GroundCover.Cover.Wheat, GeneratedWorld.Vegetation(plains, chapter).CoverFor("field_wheat_ripe.tif")!.Grows);
        Assert.Empty(GeneratedWorld.CoverPicks(BiomeProfile.Named("desert")!));
        // The corn's rows, tassels and stretched art pass through; the hay keeps the defaults.
        var farm = GeneratedWorld.CoverPicks(BiomeProfile.Named("appalachia")!);
        var corn = farm.Single(p => p.Texture == "field_corn.tif");
        Assert.True(corn.RowM > 0f && corn.TopTint != null && corn.TopFrom < 1f && corn.ArtSpanM > 0f);
        var hay = farm.Single(p => p.Texture == "field_hay.tif");
        Assert.True(hay.RowM == 0f && hay.TopTint == null && hay.TopFrom == 1f && hay.ArtSpanM == 0f);
        string json = File.ReadAllText(DesertPath).Replace("\"texture\": \"airfield_paved\"", "\"texture\": \"airfield_paved\", \"cover\": \"hay\"");
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json));
        Assert.Equal(GroundCover.Cover.Crop, GeneratedWorld.CoverPicks(BiomeProfile.Parse(json.Replace("\"cover\": \"hay\"", "\"cover\": \"crop\""))).Single().Grows);
    }

    /// <summary>Every known biome has its tile set beside its profile. A biome is found by name in any case, the same profile
    /// each time, and a name no profile has finds none.</summary>
    [Fact]
    public void ABiomeIsFoundByItsProfilesName()
    {
        Assert.Contains("desert", BiomeProfile.Known);
        Assert.All(BiomeProfile.Known, b => Assert.True(File.Exists(Path.Combine(BiomeProfile.Folder, b + ".json")), $"no tile set beside {b}'s profile"));
        Assert.Same(BiomeProfile.Named("desert"), BiomeProfile.Named("DESERT"));
        Assert.Equal(("desert", "C2"), (BiomeProfile.Named("desert")!.Biome, BiomeProfile.Named("desert")!.Chapter));
        Assert.Null(BiomeProfile.Named("tundra"));
        Assert.Null(BiomeProfile.Named("../generated_tiles/desert"));
    }

    /// <summary>An unedited profile writes its file back byte for byte, with the checkout's line endings or with LF.</summary>
    [Fact]
    public void AnUneditedProfileWritesItsFileBackUnchanged()
    {
        byte[] bytes = File.ReadAllBytes(DesertPath);
        string text = Encoding.UTF8.GetString(bytes);
        Assert.Equal(bytes, Encoding.UTF8.GetBytes(BiomeProfile.Write(text, BiomeProfile.Parse(text))));
        string lf = text.Replace("\r\n", "\n");
        Assert.Equal(lf, BiomeProfile.Write(lf, BiomeProfile.Parse(lf)));
    }

    /// <summary>An edit rewrites only its own numbers, in shortest round-trip form and a whole key as an integer, and reads
    /// back as the edited profile. A change outside the numbers is refused rather than dropped.</summary>
    [Fact]
    public void AnEditWritesOnlyItsNumbers()
    {
        string text = File.ReadAllText(DesertPath);
        var edited = BiomeProfile.Parse(text).With("hills.depth", 200).With("tone.depth", 0.3).With("sea.coast_cells", 7);
        string written = BiomeProfile.Write(text, edited);
        string expected = text.Replace("\"depth\": 130", "\"depth\": 200").Replace("\"depth\": 0.22", "\"depth\": 0.3")
            .Replace("\"coast_cells\": 6", "\"coast_cells\": 7");
        Assert.Equal(expected, written);
        Assert.Equal(edited.ToJson(), BiomeProfile.Parse(written).ToJson());
        Assert.Throws<InvalidOperationException>(() => BiomeProfile.Write(text, BiomeProfile.Parse(text) with { Chapter = "C3" }));
    }

    /// <summary>Every number is found by its key, the whole ones flagged, and the lists left out. A key naming no number and
    /// a fraction in a whole one are refused; <see cref="BiomeProfile.Changes"/> names exactly the edits.</summary>
    [Fact]
    public void ANumberIsSetByItsKey()
    {
        var desert = BiomeProfile.Load(DesertPath);
        Assert.Equal(new[] { "sea.coast_cells", "sea.knot_corners", "sea.islands_min", "sea.islands_max", "sea.margin_cells", "parallel_ridges.saddles_max", "lines.gaps_min", "lines.gaps_max", "lines.hollow_creeks", "lines.sidings_min", "lines.sidings_max", "lines.rail_bends",
            "volcanoes.cones", "tumbleweeds.count",
            "pads.small_min", "pads.small_max", "pads.medium_min", "pads.medium_max", "pads.large_min", "pads.large_max", "mesas.count_min", "mesas.count_max", "fields.split",
            "settlements.towns_min", "settlements.towns_max", "settlements.bases_min", "settlements.bases_max", "settlements.barns_min", "settlements.barns_max",
            "coal_towns.towns_min", "coal_towns.towns_max", "coal_towns.rows_min", "coal_towns.rows_max", "coal_towns.heaps_min", "coal_towns.heaps_max",
            "farms.farms_max", "camps.camps_min", "camps.camps_max", "camps.hideouts_min", "camps.hideouts_max",
            "trees.rows_min", "trees.rows_max", "trees.yard_trees_min", "trees.yard_trees_max", "trees.dead_min", "trees.dead_max",
            "forest.cuts_min", "forest.cuts_max" },
            BiomeProfile.Numbers.Where(n => n.Whole).Select(n => n.Key));
        Assert.DoesNotContain(BiomeProfile.Numbers, n => n.Key.StartsWith("map.sea_colour", StringComparison.Ordinal));
        Assert.Equal((130.0, 0.7, 2.0), (desert.Number("hills.depth"), desert.Number("rock_slope"), desert.Number("sea.noise_gain")));
        Assert.All(BiomeProfile.Numbers, n => Assert.Equal(desert.Number(n.Key), desert.With(n.Key, desert.Number(n.Key)).Number(n.Key)));
        Assert.Throws<ArgumentException>(() => desert.With("hills.height", 1));
        Assert.Throws<JsonException>(() => desert.With("sea.coast_cells", 6.5));
        var edited = desert.With("swell.depth", 30).With("stones.scree_per_ha", 120.5);
        Assert.Equal(new[] { "swell.depth 25 -> 30", "stones.scree_per_ha 100 -> 120.5" }, BiomeProfile.Changes(desert, edited));
        Assert.Empty(BiomeProfile.Changes(desert, BiomeProfile.Load(DesertPath)));
    }

    /// <summary>Every generated biome reads its lighting and cloud shadow tunes from files of its own, never from the
    /// shared tables. A biome naming no state starts as a copy of the chapter it borrows. An own state is a
    /// weather file: one zone, no whiteout band, a cloud layer, a zenith and a light facing its sun.</summary>
    [Fact]
    public void EveryBiomeReadsItsSkyFromItsOwnFiles()
    {
        string data = Path.Combine(TestData.RepoRoot, "CSVM", "data");
        var sharedLight = LightingTable.Parse(File.ReadAllText(Path.Combine(data, "lighting.json")));
        var sharedCloud = CloudShadowChapters.Parse(File.ReadAllText(Path.Combine(data, "cloud_shadows.json")));
        Assert.Null(SessionSpec.Parse(new[] { "--chapter=C2" }).World.SkyFile(BiomeProfile.LightingFile));
        foreach (string biome in BiomeProfile.Known)
        {
            var world = SessionSpec.Parse(new[] { $"--stage=generated:{biome},1" }).World;
            string key = biome.ToUpperInvariant();
            string lightFile = world.SkyFile(BiomeProfile.LightingFile)!, cloudFile = world.SkyFile(BiomeProfile.CloudShadowFile)!;
            Assert.Equal((key, BiomeProfile.SkyFile(biome, "lighting.json"), BiomeProfile.SkyFile(biome, "cloud_shadows.json")), (world.SkyChapter, lightFile, cloudFile));
            var light = LightingTable.Parse(File.ReadAllText(lightFile));
            var cloud = CloudShadowChapters.Parse(File.ReadAllText(cloudFile));
            Assert.Empty(light.Warnings);
            Assert.Empty(cloud.Warnings);
            Assert.NotEmpty(light.ChapterFields(key, "zone1"));
            // A cloud lab save into the biome's file keeps its tune under the biome's key.
            string saved = CloudShadowChapters.WithEntry(File.ReadAllText(cloudFile), key, cloud.For(key, clouds: true), clouds: true);
            Assert.Equal(cloud.For(key, clouds: true), CloudShadowChapters.Parse(saved).For(key, clouds: true));
            // The shared tables file nothing under a biome's name.
            Assert.Empty(sharedLight.ChapterFields(key, "zone1"));
            Assert.Equal(CloudShadowPattern.Tune.Default, sharedCloud.For(key));
            if (world.Sky != null)
            {
                continue;
            }

            Assert.Equal(world.Mission, world.SkyMission);
            Assert.Equal(sharedLight.For(world.Chapter, world.Mission, "zone1", LightingTable.Layers), light.For(key, world.SkyMission, "zone1", LightingTable.Layers));
            Assert.Equal(sharedLight.For(world.Chapter, world.Mission, "zone1"), light.For(key, world.SkyMission, "zone1"));
            Assert.Equal((sharedCloud.For(world.Chapter), sharedCloud.For(world.Chapter, clouds: true)), (cloud.For(key), cloud.For(key, clouds: true)));
        }

        var own = SessionSpec.Parse(new[] { "--stage=generated:appalachia,1" }).World;
        Assert.Equal(("C2", "afternoon", "AFTERNOON"), (own.Chapter, own.Sky, own.SkyMission));
        Assert.Equal(BiomeProfile.SkyTime.Day, own.SkyTime);
        Assert.Equal(new[] { ("afternoon", BiomeProfile.SkyTime.Day), ("mist", BiomeProfile.SkyTime.Dawn), ("dusk", BiomeProfile.SkyTime.Dusk), ("night", BiomeProfile.SkyTime.Night) },
            BiomeProfile.Named("appalachia")!.Sky.States.Select(s => (s.Name, s.Time)));
        Assert.Equal(new[] { ("haze", BiomeProfile.SkyTime.Day), ("dawn", BiomeProfile.SkyTime.Dawn), ("dusk", BiomeProfile.SkyTime.Dusk), ("night", BiomeProfile.SkyTime.Night) },
            BiomeProfile.Named("desert")!.Sky.States.Select(s => (s.Name, s.Time)));
        // A biome listing any sky lists all four times, so a roll on a time always finds one.
        Assert.All(BiomeProfile.Known.Select(b => BiomeProfile.Named(b)!.Sky.States).Where(s => s.Any()), s => Assert.Equal(4, s.Select(x => x.Time).Distinct().Count()));
        Assert.Equal(("haze", BiomeProfile.SkyTime.Day), (SessionSpec.Parse(new[] { "--stage=generated:desert,1" }).World.Sky, SessionSpec.Parse(new[] { "--stage=generated:desert,1" }).World.SkyTime));
        Assert.Equal(new[] { ("day", BiomeProfile.SkyTime.Day), ("dawn", BiomeProfile.SkyTime.Dawn), ("dusk", BiomeProfile.SkyTime.Dusk), ("night", BiomeProfile.SkyTime.Night) },
            BiomeProfile.Named("plains")!.Sky.States.Select(s => (s.Name, s.Time)));
        Assert.Equal(new[] { ("day", BiomeProfile.SkyTime.Day), ("dawn", BiomeProfile.SkyTime.Dawn), ("dusk", BiomeProfile.SkyTime.Dusk), ("night", BiomeProfile.SkyTime.Night) },
            BiomeProfile.Named("islands")!.Sky.States.Select(s => (s.Name, s.Time)));
        var isles = SessionSpec.Parse(new[] { "--stage=generated:islands,1" }).World;
        Assert.Equal(("C3", "day", "DAY"), (isles.Chapter, isles.Sky, isles.SkyMission));
        foreach (var (biome, state, time) in new[] { "appalachia", "desert", "islands", "plains" }.SelectMany(b => BiomeProfile.Named(b)!.Sky.States.Select(s => (b, s.Name, s.Time))))
        {
            var weather = WeatherState.Load(BiomeSky.Weather(biome, state))!;
            Assert.Equal(new[] { "zone1" }, weather.ZoneNames);
            Assert.False(weather.HasCloudBand);
            Assert.NotNull(weather.Zenith);
            var zone = weather.Zone("zone1");
            Assert.True(zone.FogFar > zone.FogNear && zone.FogHigh > zone.FogLow && weather.CloudLayer is { } layer && layer.Top > layer.Bottom);
            // A deck fills the layer's lowest 150 m, and a plane stalls in the thin air over 2,000 m. This leaves 350 m to fly over it.
            Assert.True(weather.CloudLayer!.Value.Bottom <= 1500f, $"{biome} {state}: a cloud floor at {weather.CloudLayer.Value.Bottom} m");
            // Night's fog is dark enough for the shaders' own fog-colour night test, every other time's bright enough not to be.
            Assert.Equal(time == BiomeProfile.SkyTime.Night, WeatherRig.IsNightZone(zone));
            var facing = WeatherRig.OrientationToward(BiomeSky.SunDirection(zone));
            Assert.Equal(zone.SunOrientation.X, facing.X, 4);
            Assert.Equal(1f, Mathf.Cos(zone.SunOrientation.Y - facing.Y), 4);
            // Only Appalachia's mist names a valley mist; its top stands over the river's median level, and no river draws none.
            bool misty = (biome, state) == ("appalachia", "mist");
            Assert.Equal(misty, weather.ValleyMist != null);
            var river = new GeneratedLines.Line(0, GeneratedLines.LineKind.River, new[] { 100f, 140f, 120f }.Select(w => new GeneratedLines.LinePoint(Vector2.Zero, w, 80f, Vector2.Right, 0f, w - 2f, false)).ToList(), -1, 0f);
            var mist = BiomeSky.Mist(weather, river);
            Assert.Equal(weather.ValleyMist is { } m ? new Vector4(120f + m.X, m.Y, 3f / m.Z, m.W) : Vector4.Zero, mist);
            Assert.Equal(Vector4.Zero, BiomeSky.Mist(weather, null));
            // The mist's floor layer thickens from its top over the same median level down to the river.
            var floor = weather.ValleyMistFloor;
            Assert.Equal(misty, floor.Y > 0f);
            Assert.Equal(floor.Y > 0f ? new Vector4(120f + floor.X, floor.X, floor.Y, 0f) : Vector4.Zero, BiomeSky.MistFloor(weather, river));
            Assert.Equal(Vector4.Zero, BiomeSky.MistFloor(weather, null));
        }

        // The mist's smoothed ground keeps a level ground level and softens a cliff into a ramp whose width the radius sets.
        var level = BiomeSky.SmoothGround((x, z) => 50f, Vector2.Zero, 512f, 32f, 96f, out int side);
        Assert.Equal(32, side);
        Assert.All(level, h => Assert.Equal(50f, h, 3));
        var cliff = BiomeSky.SmoothGround((x, z) => x < 0f ? 0f : 100f, Vector2.Zero, 512f, 32f, 96f, out _);
        var row = cliff.Take(side).ToArray();
        Assert.Equal(0f, row[0], 3);
        Assert.Equal(100f, row[^1], 3);
        Assert.True(row.Zip(row.Skip(1)).All(p => p.Second >= p.First) && row[15] > 10f && row[16] < 90f);

        Assert.Equal("mist", SessionSpec.Parse(new[] { "--stage=generated:appalachia,1", "--sky=MIST" }).World.Sky);
        Assert.Equal("afternoon", SessionSpec.Parse(new[] { "--stage=generated:appalachia,1", "--sky=fog" }).World.Sky);
        Assert.Equal(("day", "night"), (SessionSpec.Parse(new[] { "--stage=generated:plains,1", "--sky=mist" }).World.Sky, SessionSpec.Parse(new[] { "--stage=generated:plains,1", "--sky=night" }).World.Sky));
        Assert.Equal("haze", SessionSpec.Parse(new[] { "--stage=generated:desert,1", "--sky=mist" }).World.Sky);

        // The biome lab's save leaves the states as written, and a state with no name is refused.
        string text = File.ReadAllText(Path.Combine(BiomeProfile.Folder, "appalachia_profile.json"));
        Assert.Equal(text, BiomeProfile.Write(text, BiomeProfile.Parse(text)));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(text.Replace("\"afternoon\"", "\"\"")));
    }

    /// <summary>A sky state's time is a lower-case name of the four, never a number. A biome listing any sky lists a day
    /// one. The first listed of a time is its default, and a plain stage flies the default day wherever it stands.</summary>
    [Fact]
    public void ASkyStateCarriesATime()
    {
        string text = File.ReadAllText(Path.Combine(BiomeProfile.Folder, "appalachia_profile.json"));
        const string Mist = "{ \"name\": \"mist\", \"time\": \"dawn\" }";
        Assert.Contains(Mist, text, StringComparison.Ordinal);
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(text.Replace(Mist, "{ \"name\": \"mist\", \"time\": \"noon\" }", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(text.Replace(Mist, "{ \"name\": \"mist\", \"time\": 0 }", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(text.Replace("\"time\": \"day\"", "\"time\": \"dusk\"", StringComparison.Ordinal)));

        BiomeProfile.SkyState S(string name, BiomeProfile.SkyTime time) => new() { Name = name, Time = time };
        var sky = new BiomeProfile.SkyTune { States = new[] { S("mist", BiomeProfile.SkyTime.Dawn), S("noon", BiomeProfile.SkyTime.Day), S("haze", BiomeProfile.SkyTime.Dawn) }, Weather = new Dictionary<string, int>(), DustColour = null };
        Assert.Equal(("noon", "mist", null), (sky.Default(BiomeProfile.SkyTime.Day)?.Name, sky.Default(BiomeProfile.SkyTime.Dawn)?.Name, sky.Default(BiomeProfile.SkyTime.Night)?.Name));
        var more = sky with { States = sky.States.Append(S("storm", BiomeProfile.SkyTime.Day)).ToList() };
        Assert.Equal(("noon", "mist"), (more.Default(BiomeProfile.SkyTime.Day)?.Name, more.Default(BiomeProfile.SkyTime.Dawn)?.Name));
    }

    /// <summary>A biome's own sky is night by its time, whatever its fog. A chapter zone keeps the dark-fog rule.</summary>
    [Fact]
    public void ABiomesSkyIsNightByItsTime()
    {
        var dark = new WeatherState.ZoneWeather(new Color(0.05f, 0.05f, 0.1f), 100f, 1000f, 0f, 100f, 2000f, 1f, Vector3.Zero, 1f, 0.5f, Colors.White, Colors.White);
        var bright = dark with { FogColor = new Color(0.8f, 0.8f, 0.85f) };
        Assert.True(WeatherRig.IsNightZone(dark));
        Assert.False(WeatherRig.IsNightZone(bright));
        Assert.False(WeatherRig.IsNightZone(dark with { Night = false }));
        Assert.True(WeatherRig.IsNightZone(bright with { Night = true }));

        // The volumetric clouds light a chapter's night as day, but a biome's night stays night under them.
        try
        {
            WeatherRig.NightOff = true;
            Assert.False(WeatherRig.IsNightZone(dark));
            Assert.True(WeatherRig.IsNightZone(dark with { Night = true }));
        }
        finally
        {
            WeatherRig.NightOff = false;
        }
    }
}

/// <summary>The biome profiles are one table for the whole process, so a test that replaces one runs alone.</summary>
[CollectionDefinition(nameof(SharedBiomeProfiles), DisableParallelization = true)]
public class SharedBiomeProfiles
{
}

/// <summary>A plain stage over a biome whose dawn is listed first flies the default day. It replaces the islands' profile
/// for a moment, so it runs alone.</summary>
[Collection(nameof(SharedBiomeProfiles))]
[Trait("Tier", "Quick")]
public class BiomeDefaultSkyTests
{
    [Fact]
    public void APlainStageFliesTheDefaultDay_WhereADawnIsListedFirst()
    {
        BiomeProfile.SkyState S(string name, BiomeProfile.SkyTime time) => new() { Name = name, Time = time };
        var islands = BiomeProfile.Named("islands")!;
        try
        {
            BiomeProfile.Replace(islands with { Sky = islands.Sky with { States = new[] { S("mist", BiomeProfile.SkyTime.Dawn), S("noon", BiomeProfile.SkyTime.Day) } } });
            var world = SessionSpec.Parse(new[] { "--stage=generated:islands,1" }).World;
            Assert.Equal(("noon", BiomeProfile.SkyTime.Day), (world.Sky, world.SkyTime));
        }
        finally
        {
            BiomeProfile.Replace(islands);
        }
    }
}
