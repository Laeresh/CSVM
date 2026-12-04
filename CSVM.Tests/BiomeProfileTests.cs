using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Mech3;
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

    /// <summary>A ground naming a cover adds a cards-only pick on the texture its quads carry, with its height and keep.
    /// It comes ahead of the chapter's own picks. The desert names none, and a cover that is not a cover kind is refused.</summary>
    [Fact]
    public void AGroundsCoverBecomesAPickOnItsTexture()
    {
        var plains = BiomeProfile.Named("plains")!;
        var picks = GeneratedWorld.CoverPicks(plains);
        Assert.Equal(new CoverPick("terpat04.tif", GroundCover.Cover.Grass, CardsOnly: true, Height: 0.7f, Keep: 0.6f), picks.Single(p => p.Texture == "terpat04.tif"));
        Assert.Equal(new CoverPick("plains_wheat_ripe.tif", GroundCover.Cover.Wheat, CardsOnly: true, Height: 0.8f), picks.Single(p => p.Texture == "plains_wheat_ripe.tif"));
        Assert.DoesNotContain(picks, p => p.Texture.StartsWith("plains_fallow", StringComparison.Ordinal) || p.Texture.StartsWith("plains_scoured", StringComparison.Ordinal));
        var chapter = new VegetationEntry { Cover = new[] { new CoverPick("plains_wheat_ripe.tif", GroundCover.Cover.Grass) } };
        Assert.Equal(GroundCover.Cover.Wheat, GeneratedWorld.Vegetation(plains, chapter).CoverFor("plains_wheat_ripe.tif")!.Grows);
        Assert.Empty(GeneratedWorld.CoverPicks(BiomeProfile.Named("desert")!));
        string json = File.ReadAllText(DesertPath).Replace("\"texture\": \"desert_paved\"", "\"texture\": \"desert_paved\", \"cover\": \"hay\"");
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json));
        Assert.Equal(GroundCover.Cover.Crop, GeneratedWorld.CoverPicks(BiomeProfile.Parse(json.Replace("hay", "crop"))).Single().Grows);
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
        Assert.Equal(new[] { "sea.coast_cells", "sea.knot_corners", "sea.islands_min", "sea.islands_max", "sea.margin_cells", "parallel_ridges.saddles_max", "lines.gaps_min", "lines.gaps_max", "lines.hollow_creeks", "lines.sidings_min", "lines.sidings_max",
            "volcanoes.cones",
            "pads.small_min", "pads.small_max", "pads.medium_min", "pads.medium_max", "pads.large_min", "pads.large_max", "mesas.count_min", "mesas.count_max", "fields.split",
            "settlements.towns_min", "settlements.towns_max", "settlements.bases_min", "settlements.bases_max", "settlements.barns_min", "settlements.barns_max",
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
}
