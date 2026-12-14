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

    /// <summary>Every class model holds exactly the gun and flak turrets its class resolves to, each with its rig and hull.
    /// An engine mount stands on top of its pod, in the rigger's pod order.</summary>
    [Fact]
    public void EachModelHoldsItsClassesTurrets()
    {
        var rules = ZeppelinRules.Parse("rules.json", File.ReadAllBytes(Path.Combine(Classes, "rules.json")));
        var echo = Class("echo");
        Assert.Equal(6, echo.Turrets.Count);
        foreach (string file in Directory.GetFiles(Classes, "*.json").Where(f => Path.GetFileName(f) != "rules.json" && HasShape(f)))
        {
            var cls = ZeppelinClass.Resolve(Path.GetFileName(file), File.ReadAllBytes(file), rules);
            string path = Path.Combine(Models, cls.Name + ".glb.bin");
            string[] nodes = Nodes(path);
            var at = Positions(path);
            foreach (var (kind, prefix) in new[] { ("gun", string.Empty), ("flak", "flak_") })
            {
                var mounts = cls.Turrets.Where(t => t.Kind == kind).ToList();
                Assert.Equal(Enumerable.Range(0, mounts.Count).Select(i => $"{prefix}turret{i}").Order(StringComparer.Ordinal), nodes.Where(n => Numbered(n, prefix + "turret")).Order(StringComparer.Ordinal));
                for (int i = 0; i < mounts.Count; i++)
                {
                    foreach (string part in new[] { $"{prefix}gun{i}", $"{prefix}turret{i}_wreck", $"{prefix}turret{i}_at", $"{prefix}gun{i}_at", $"{prefix}firepoint{i}", $"col_{prefix}turret{i}" })
                    {
                        Assert.Contains(part, nodes);
                    }
                }
            }

            var engine = cls.Turrets.Select((t, i) => (t, Number: cls.Turrets.Take(i).Count(o => o.Kind == t.Kind))).Where(m => m.t.Place == "engine").ToList();
            for (int k = 0; k < engine.Count; k++)
            {
                string pod = k < cls.Engines / 2 ? $"leng{k + 1}" : $"reng{k - (cls.Engines / 2) + 1}";
                var turret = at[$"{(engine[k].t.Kind == "flak" ? "flak_" : string.Empty)}turret{engine[k].Number}_at"];
                var hub = at[pod + "_hub"];
                Assert.True(Math.Abs(turret[0] - hub[0]) < 1f && Math.Abs(turret[2] - hub[2]) < 10f && turret[1] > hub[1], $"{cls.Name} engine mount {k} stands on {pod}");
            }
        }
    }

    /// <summary>The rigger counts gun and flak turrets apart, each against its own kind in the class.</summary>
    [Fact]
    public void TheRiggerCountsEachTurretKind()
    {
        var echo = Class("echo");
        string[] nodes = Nodes(Path.Combine(Models, "echo.glb.bin"));
        Assert.Null(CSVM.Session.World.ZeppelinRigger.Mismatch(echo, nodes));
        Assert.Equal("class echo: the model holds 5 gun turret(s), the class 6", CSVM.Session.World.ZeppelinRigger.Mismatch(echo, nodes.Where(n => n != "turret5")));
        Assert.Equal("class echo: the model holds 1 flak turret(s), the class 0", CSVM.Session.World.ZeppelinRigger.Mismatch(echo, nodes.Append("flak_turret0")));
        var flak = echo with { Turrets = echo.Turrets.Append(new ZeppelinTurret("flak", "tail", null, 1, "wep_27")).ToArray() };
        Assert.Equal("class echo: the model holds 0 flak turret(s), the class 1", CSVM.Session.World.ZeppelinRigger.Mismatch(flak, nodes));
        Assert.Null(CSVM.Session.World.ZeppelinRigger.Mismatch(flak, nodes.Append("flak_turret0")));
    }

    private static ZeppelinClass Class(string name)
    {
        var rules = ZeppelinRules.Parse("rules.json", File.ReadAllBytes(Path.Combine(Classes, "rules.json")));
        return ZeppelinClass.Resolve(name + ".json", File.ReadAllBytes(Path.Combine(Classes, name + ".json")), rules);
    }

    private static System.Collections.Generic.Dictionary<string, float[]> Positions(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
        return doc.RootElement.GetProperty("nodes").EnumerateArray().Where(e => e.TryGetProperty("translation", out _))
            .ToDictionary(e => e.GetProperty("name").GetString() ?? string.Empty, e => e.GetProperty("translation").EnumerateArray().Select(v => v.GetSingle()).ToArray());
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
