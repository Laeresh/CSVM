using System.Globalization;
using System.IO;
using System.Linq;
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

    /// <summary>A profile missing a value, naming an unknown one, or leaving out a ground name the code reads is refused.</summary>
    [Fact]
    public void AnIncompleteOrMisspeltProfileIsRefused()
    {
        string json = File.ReadAllText(DesertPath);
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace("\"beach_top\": 20,", string.Empty)));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace("\"beach_top\": 20,", "\"beach_tops\": 20,")));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace(", \"edge\": \"desert_scrub_edge\"", string.Empty)));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(json.Replace("[0.18, 0.30, 0.34]", "[0.18, 0.30]")));
    }
}
