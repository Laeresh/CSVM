using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using Xunit;

namespace CSVM.Tests;

/// <summary>The coal-town model set in <c>data/appalachia_models</c> (<see cref="GeneratedModels"/>), read off the files
/// without the engine: each model's nodes, baked textures and destructible definition.</summary>
[Trait("Tier", "Quick")]
public class AppalachiaModelsTests
{
    private static readonly string[] Expected =
    {
        "company_house", "company_house_2", "company_house_3", "company_store", "church", "depot", "water_tower", "tipple", "headframe", "powerhouse",
        "hopper_loaded", "hopper_empty", "boxcar", "caboose", "locomotive", "flak_pit", "dump_stack", "dump_tarp", "dump_drums",
        "flak_car", "quad_car",
    };

    // The models carrying a gun: the biome battery and the train's two gun cars.
    private static readonly string[] Gunned = { "flak_pit", "flak_car", "quad_car" };

    /// <summary>Every coal-town model is placeable from the set's folder, with hit points and effects. A company-house paint is the company house.</summary>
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
        Assert.Equal("company_house", GeneratedModels.BaseOf("company_house_3"));
        Assert.Equal(GeneratedModels.Folder, GeneratedModels.FolderOf("barn"));
    }

    /// <summary>Each file holds the model, its far stand-in and hulls. An intact file adds the wreck, its stand-in and hulls.
    /// Each material's baked texture lies beside it, the standing one with its normal map.</summary>
    [Fact]
    public void EveryModelLoadsWithItsWreckAndStandIn()
    {
        foreach (string name in Expected)
        {
            var (nodes, materials) = Gltf(Path.Combine(GeneratedModels.AppalachiaFolder, name + ".glb.bin"));
            Assert.Contains("near0", nodes);
            Assert.Contains("far", nodes);
            Assert.Contains("collision0", nodes);
            Assert.Contains("ap_" + Stem(name), materials);
            Assert.True(File.Exists(Path.Combine(GeneratedModels.AppalachiaFolder, $"ap_{Stem(name)}_n.jpg.bin")), name);
            if (GeneratedModels.BaseOf(name) != name)
            {
                Assert.DoesNotContain("wreck_near0", nodes);
                continue;
            }
            Assert.Contains("wreck_near0", nodes);
            Assert.Contains("wreck_far", nodes);
            Assert.Contains("wreck_collision0", nodes);
            Assert.Contains($"ap_{Stem(name)}_wreck", materials);
            foreach (string m in materials.Where(m => m != "collision"))
                Assert.True(File.Exists(Path.Combine(GeneratedModels.AppalachiaFolder, m + ".jpg.bin")), $"{name}: {m}");
        }
    }

    /// <summary>The mine stands as its three coal-town files about one point, and the powerhouse's smoke rises where its
    /// file's <c>smoke0</c> node marks the stack's mouth.</summary>
    [Fact]
    public void TheMineStandsAsItsPartsWithTheStackMouthMarked()
    {
        var parts = GeneratedModels.Complexes["mine"];
        Assert.Equal(new[] { "tipple", "headframe", "powerhouse" }, parts.Select(p => p.Model));
        Assert.All(parts, p => Assert.Equal(GeneratedModels.AppalachiaFolder, GeneratedModels.FolderOf(p.Model)));
        byte[] bytes = File.ReadAllBytes(Path.Combine(GeneratedModels.AppalachiaFolder, "powerhouse.glb.bin"));
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
        var node = doc.RootElement.GetProperty("nodes").EnumerateArray().Single(n => n.GetProperty("name").GetString() == "smoke0");
        float[] at = node.GetProperty("translation").EnumerateArray().Select(v => v.GetSingle()).ToArray();
        var smoke = GeneratedModels.SmokeOf("powerhouse");
        Assert.NotNull(smoke);
        Assert.Equal(smoke.Value.X, at[0], 3);
        Assert.Equal(smoke.Value.Y, at[1], 3);
        Assert.Equal(smoke.Value.Z, at[2], 3);
        Assert.Null(GeneratedModels.SmokeOf("tipple"));
    }

    /// <summary>Every car's file carries two trucks of its own that swivel, the locomotive's adding its four drivers and each side's
    /// rods and crosshead. No other coal-town file has a moving part.</summary>
    [Fact]
    public void EveryCarCarriesItsMovingParts()
    {
        string[] rods = { "axle0", "axle1", "axle2", "axle3", "rods0", "rods1", "main0", "main1", "head0", "head1" };
        string[] stock = { "hopper_loaded", "hopper_empty", "boxcar", "caboose", "locomotive", "flak_car", "quad_car" };
        bool Moving(string n) => System.Text.RegularExpressions.Regex.IsMatch(n, "^(truck|axle|rods|main|head)[0-9]+$");
        foreach (string model in Expected.Where(m => GeneratedModels.BaseOf(m) == m))
        {
            var (nodes, _) = Gltf(Path.Combine(GeneratedModels.AppalachiaFolder, model + ".glb.bin"));
            var want = !stock.Contains(model) ? Array.Empty<string>() : new[] { "truck0", "truck1" }.Concat(model == "locomotive" ? rods : Array.Empty<string>());
            Assert.Equal(want.Order(), nodes.Where(Moving).Order());
        }
    }

    /// <summary>Each gunned file carries its traverse and gun meshes and marks the three rig points where
    /// <see cref="GeneratedModels"/> builds the gunner's site. No model but these and the Plains battery has a rig.</summary>
    [Fact]
    public void EachGunMarksItsRigWhereTheDefinitionHoldsIt()
    {
        foreach (string model in Gunned)
        {
            var (nodes, _) = Gltf(Path.Combine(GeneratedModels.AppalachiaFolder, model + ".glb.bin"));
            Assert.Contains("turret0", nodes);
            Assert.Contains("gun0", nodes);
            var rig = GeneratedModels.RigOf(model);
            Assert.NotNull(rig);
            byte[] bytes = File.ReadAllBytes(Path.Combine(GeneratedModels.AppalachiaFolder, model + ".glb.bin"));
            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
            foreach (var (name, want) in new[] { ("turret", rig.Yaw), ("gun", rig.Pitch), ("firepoint", rig.Muzzle) })
            {
                var node = doc.RootElement.GetProperty("nodes").EnumerateArray().Single(n => n.GetProperty("name").GetString() == name);
                float[] at = node.GetProperty("translation").EnumerateArray().Select(v => v.GetSingle()).ToArray();
                Assert.Equal(want.X, at[0], 3);
                Assert.Equal(want.Y, at[1], 3);
                Assert.Equal(want.Z, at[2], 3);
            }
            Assert.True(rig.Muzzle.Z < rig.Pitch.Z, $"{model}: the barrel lies along -Z at no elevation");
        }
        Assert.Equal(30f, GeneratedModels.HealthOf("flak_pit"));
        Assert.All(GeneratedModels.Names.Where(n => !Gunned.Contains(GeneratedModels.BaseOf(n)) && GeneratedModels.BaseOf(n) != "flak_battery"),
            n => Assert.Null(GeneratedModels.RigOf(n)));
    }

    /// <summary>Each gun's site binds one standalone ai.zrd entry, each <c>*</c> of its NODES one optional digit. The battery
    /// and the flak car take the chapter AA gunner. The four-barrel car takes the original's train gunner, held at 20 to 80
    /// degrees. Every entry's PARTS are the site's <c>turret</c>, <c>gun</c> and <c>firepoint</c>.</summary>
    [ExtractedDataFact]
    public void EachGunSiteBindsItsGunner()
    {
        var defs = TurretDefs.Load(TestZrdr.Root);
        foreach (var (model, title) in new[] { ("flak_pit", "MSG_TUR_AAA"), ("flak_car", "MSG_TUR_AAA"), ("quad_car", "MSG_TUR_TRAIN") })
        {
            string site = GeneratedModels.RigOf(model)!.Site;
            bool Takes(string pattern) => System.Text.RegularExpressions.Regex.IsMatch(site,
                "^" + System.Text.RegularExpressions.Regex.Escape(pattern.Replace("*", "\u0001")).Replace("\u0001", "\\d?") + "$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var def = Assert.Single(defs.All.Where(d => d.NodePatterns.Any(p => p.Count == 1 && Takes(p[0]))));
            Assert.Equal(title, def.Title);
            Assert.Equal(("turret", "gun"), (def.YawNode, def.PitchNode));
            Assert.Equal(new[] { "firepoint" }, def.Firepoints);
            Assert.Null(def.YawMinDeg);
            if (title == "MSG_TUR_AAA")
                Assert.Null(def.PitchMinDeg);
        }
        var train = defs.All.Single(d => d.Title == "MSG_TUR_TRAIN");
        Assert.Equal(20f, train.PitchMinDeg);
        Assert.Equal(80f, train.PitchMaxDeg);
    }

    // A model's texture stem after ap_: the flak pit's file draws the textures it was baked with as flak_battery.
    private static string Stem(string model) => model == "flak_pit" ? "flak_battery" : model;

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
