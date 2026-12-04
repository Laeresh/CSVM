using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CSVM.Mech3;
using Xunit;

namespace CSVM.Tests;

/// <summary>The farms, lumber camps and hideouts in <c>data/appalachia_models</c> (<c>farms.py</c>), read off the files
/// without the engine. Each model's nodes, textures and definition are checked, and the three groups.</summary>
[Trait("Tier", "Quick")]
public class FarmModelsTests
{
    private static readonly string[] Expected =
    {
        "farmhouse", "farmhouse_2", "bank_barn", "springhouse", "corn_crib", "silo", "chicken_house", "wagon_shed", "pump_trough",
        "fence_split", "fence_wire", "sawmill", "log_deck", "lumber_stacks", "bunkhouse", "cookhouse", "camp_stable", "log_loader",
        "log_car", "tipple_ruin", "mine_portal", "still", "plane_shelter", "fuel_dump", "lookout", "radio_mast",
    };

    /// <summary>Each model is placeable from the set's folder with hit points and effects. The second farmhouse is the first.</summary>
    [Fact]
    public void EveryModelHasACompleteDefinition()
    {
        foreach (string name in Expected)
        {
            Assert.Contains(name, GeneratedModels.Names);
            Assert.Equal(GeneratedModels.AppalachiaFolder, GeneratedModels.FolderOf(name));
            Assert.True(GeneratedModels.HealthOf(name) > 0f, name);
            var fx = GeneratedModels.EffectsOf(name);
            Assert.False(string.IsNullOrEmpty(fx.Smoke) || string.IsNullOrEmpty(fx.Fire) || fx.Death.Count == 0, name);
        }
        Assert.Equal("farmhouse", GeneratedModels.BaseOf("farmhouse_2"));
    }

    /// <summary>Each file holds the model, its stand-in and hulls. An intact one adds the wreck, its stand-in and hulls.
    /// Every material's baked texture lies beside it.</summary>
    [Fact]
    public void EveryModelLoadsWithItsWreckAndStandIn()
    {
        foreach (string name in Expected)
        {
            var (nodes, materials) = Gltf(Path.Combine(GeneratedModels.AppalachiaFolder, name + ".glb.bin"));
            Assert.Contains("near0", nodes);
            Assert.Contains("far", nodes);
            Assert.Contains("collision0", nodes);
            Assert.Contains("ap_" + name, materials);
            Assert.True(File.Exists(Path.Combine(GeneratedModels.AppalachiaFolder, $"ap_{name}_n.jpg.bin")), name);
            if (GeneratedModels.BaseOf(name) != name)
            {
                Assert.DoesNotContain("wreck_near0", nodes);
                continue;
            }
            Assert.Contains("wreck_near0", nodes);
            Assert.Contains("wreck_far", nodes);
            Assert.Contains("wreck_collision0", nodes);
            Assert.Contains($"ap_{name}_wreck", materials);
            foreach (string m in materials.Where(m => m != "collision"))
                Assert.True(File.Exists(Path.Combine(GeneratedModels.AppalachiaFolder, m + ".jpg.bin")), $"{name}: {m}");
        }
    }

    /// <summary>The sawmill's smoke rises where its file's <c>smoke0</c> node marks the stack's mouth.</summary>
    [Fact]
    public void TheSawmillStackMouthIsMarked()
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(GeneratedModels.AppalachiaFolder, "sawmill.glb.bin"));
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
        var node = doc.RootElement.GetProperty("nodes").EnumerateArray().Single(n => n.GetProperty("name").GetString() == "smoke0");
        float[] at = node.GetProperty("translation").EnumerateArray().Select(v => v.GetSingle()).ToArray();
        var smoke = GeneratedModels.SmokeOf("sawmill");
        Assert.NotNull(smoke);
        Assert.Equal(smoke.Value.X, at[0], 3);
        Assert.Equal(smoke.Value.Y, at[1], 3);
        Assert.Equal(smoke.Value.Z, at[2], 3);
    }

    /// <summary>Each group's parts and offsets in <see cref="GeneratedModels.Complexes"/> are the ones farms.py renders.</summary>
    [Theory]
    [InlineData("farmstead", "FARMSTEAD")]
    [InlineData("lumber_camp", "CAMP")]
    [InlineData("hideout", "HIDEOUT")]
    public void EachGroupMatchesTheGenerator(string complex, string table)
    {
        string py = File.ReadAllText(Path.Combine(Path.GetDirectoryName(GeneratedModels.AppalachiaFolder)!, "farms.py"));
        var pairs = Table(py, table);
        if (table == "HIDEOUT")
            pairs = pairs.Concat(Table(py, "HIDEOUT_PLAINS")).ToArray();
        var parts = GeneratedModels.Complexes[complex];
        Assert.Equal(pairs.Select(p => p.Model), parts.Select(p => p.Model));
        foreach (var ((model, x, z), part) in pairs.Zip(parts))
        {
            Assert.Equal(x, part.Offset.X);
            Assert.Equal(z, part.Offset.Y);
        }
    }

    // The ("name": (x, z)) entries of a dict literal NAME = {...} in farms.py, in order.
    private static (string Model, float X, float Z)[] Table(string py, string name)
    {
        var body = Regex.Match(py, $@"^{name} = \{{(.*?)\}}", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
        return Regex.Matches(body, @"""(\w+)"": \((-?[\d.]+), (-?[\d.]+)\)")
            .Select(m => (m.Groups[1].Value, float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), float.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)))
            .ToArray();
    }

    // A glTF binary's node and material names, from its JSON chunk.
    private static (string[] Nodes, string[] Materials) Gltf(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int length = BitConverter.ToInt32(bytes, 12);
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, length));
        string[] Names(string key) => doc.RootElement.TryGetProperty(key, out var a)
            ? a.EnumerateArray().Select(e => e.GetProperty("name").GetString() ?? string.Empty).ToArray() : Array.Empty<string>();
        return (Names("nodes"), Names("materials"));
    }
}
