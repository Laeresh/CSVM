using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Mech3;
using Xunit;

namespace CSVM.Tests;

/// <summary>The class models <c>zeppelin.py</c> builds, read off their files without the engine.</summary>
[Trait("Tier", "Quick")]
public sealed class ZeppelinModelTests
{
    private static readonly string Classes = Path.Combine(TestData.RepoRoot, "CSVM", "data", "zeppelins");

    private static readonly string Models = Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_models", "models");

    /// <summary>Every class file with a shape has a model holding exactly the sections and engine pods the class resolves to.</summary>
    [Fact]
    public void EachModelHoldsItsClassesSectionsAndPods()
    {
        var rules = ZeppelinRules.Parse("rules.json", File.ReadAllBytes(Path.Combine(Classes, "rules.json")));
        var shaped = Directory.GetFiles(Classes, "*.json").Where(f => Path.GetFileName(f) != "rules.json" && HasShape(f)).ToArray();
        Assert.NotEmpty(shaped);
        foreach (string file in shaped)
        {
            var cls = ZeppelinClass.Resolve(Path.GetFileName(file), File.ReadAllBytes(file), rules);
            string[] nodes = Nodes(Path.Combine(Models, cls.Name + ".glb.bin"));
            foreach (string part in new[] { "envelope", "frame" })
            {
                Assert.Equal(Enumerable.Range(0, cls.GasBags).Select(i => $"{part}{i}").Order(StringComparer.Ordinal), nodes.Where(n => Numbered(n, part)).Order(StringComparer.Ordinal));
            }

            int perSide = cls.Engines / 2;
            Assert.Equal(cls.Engines, nodes.Count(n => Numbered(n, "leng") || Numbered(n, "reng")));
            var parts = from side in new[] { "l", "r" } from n in Enumerable.Range(1, perSide) from part in new[] { string.Empty, "_prop", "_wreck", "_hub" }
                        select $"{side}eng{n}{part}";
            foreach (string node in parts.Concat(new[] { "fins", "near0", "mid", "far", "collision0", "debris0", "logo_r", "logo_l", "logo_fin_r", "logo_fin_l" }))
            {
                Assert.Contains(node, nodes);
            }

            foreach (string stem in new[] { cls.Name, cls.Name + "_fit" }.Concat(new[] { "nation", "corporation", "security", "pirate" }.Select(k => $"{cls.Name}_mask_{k}")))
            {
                Assert.True(File.Exists(Path.Combine(Models, stem + ".jpg.bin")), stem);
            }
        }
    }

    private static bool Numbered(string node, string prefix) =>
        node.Length > prefix.Length && node.StartsWith(prefix, StringComparison.Ordinal) && node[prefix.Length..].All(char.IsAsciiDigit);

    private static bool HasShape(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
        return doc.RootElement.TryGetProperty("shape", out var shape) && shape.EnumerateObject().Any();
    }

    private static string[] Nodes(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int length = BitConverter.ToInt32(bytes, 12);
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, length));
        return doc.RootElement.GetProperty("nodes").EnumerateArray().Select(e => e.GetProperty("name").GetString() ?? string.Empty).ToArray();
    }
}
