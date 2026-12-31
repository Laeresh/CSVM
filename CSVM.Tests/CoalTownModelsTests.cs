using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Generated;
using CSVM.Spec;
using Xunit;

namespace CSVM.Tests;

/// <summary>The coal-town model set in <c>data/generated_models</c> (<see cref="GeneratedModels"/>), read off the files
/// without the engine: each model's nodes, baked textures and destructible definition.</summary>
[Trait("Tier", "Quick")]
public class CoalTownModelsTests
{
    private static readonly string[] Expected =
    {
        "company_house", "company_house_2", "company_house_3", "company_store", "church", "depot", "water_tower", "tipple", "headframe", "powerhouse",
        "hopper_loaded", "hopper_empty", "boxcar", "caboose", "locomotive", "flak_pit", "dump_stack", "dump_tarp", "dump_drums",
        "flak_car", "quad_car", "mg_nest", "control_tower",
    };

    // The models carrying a gun: the flak pit, the machine-gun nest and the train's two gun cars.
    private static readonly string[] Gunned = { "flak_pit", "mg_nest", "fort_tower", "flak_car", "quad_car" };

    /// <summary>Every coal-town model is placeable with hit points and effects. A company-house paint is the company house.</summary>
    [Fact]
    public void EveryModelHasACompleteDefinition()
    {
        foreach (string name in Expected)
        {
            Assert.Contains(name, GeneratedModels.Names);
            Assert.True(GeneratedModels.HealthOf(name) > 0f, name);
            var fx = GeneratedModels.EffectsOf(name);
            Assert.False(string.IsNullOrEmpty(fx.Smoke) || string.IsNullOrEmpty(fx.Fire) || fx.Death.Count == 0, name);
        }
        Assert.Equal("company_house", GeneratedModels.BaseOf("company_house_3"));
    }

    /// <summary>Each file holds the model, its far stand-in and hulls. An intact file adds the wreck, its stand-in and hulls.
    /// Each material's baked texture lies beside it, the standing one with its normal map.</summary>
    [Fact]
    public void EveryModelLoadsWithItsWreckAndStandIn()
    {
        foreach (string name in Expected)
        {
            var (nodes, materials) = Gltf(Path.Combine(GeneratedModels.Folder, name + ".glb.bin"));
            Assert.Contains("near0", nodes);
            Assert.Contains("far", nodes);
            Assert.Contains("collision0", nodes);
            Assert.Contains(name, materials);
            Assert.True(File.Exists(Path.Combine(GeneratedModels.Folder, $"{name}_n.jpg.bin")), name);
            if (GeneratedModels.BaseOf(name) != name)
            {
                Assert.DoesNotContain("wreck_near0", nodes);
                continue;
            }
            Assert.Contains("wreck_near0", nodes);
            Assert.Contains("wreck_far", nodes);
            Assert.Contains("wreck_collision0", nodes);
            Assert.Contains($"{name}_wreck", materials);
            foreach (string m in materials.Where(m => m != "collision"))
                Assert.True(File.Exists(Path.Combine(GeneratedModels.Folder, m + ".jpg.bin")), $"{name}: {m}");
        }
    }

    /// <summary>The mine stands as its three coal-town files about one point, and the powerhouse's smoke rises where its
    /// file's <c>smoke0</c> node marks the stack's mouth.</summary>
    [Fact]
    public void TheMineStandsAsItsPartsWithTheStackMouthMarked()
    {
        var parts = GeneratedKits.Groups["mine"];
        Assert.Equal(new[] { "tipple", "headframe", "powerhouse" }, parts.Select(p => p.Model));
        byte[] bytes = File.ReadAllBytes(Path.Combine(GeneratedModels.Folder, "powerhouse.glb.bin"));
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
            var (nodes, _) = Gltf(Path.Combine(GeneratedModels.Folder, model + ".glb.bin"));
            var want = !stock.Contains(model) ? Array.Empty<string>() : new[] { "truck0", "truck1" }.Concat(model == "locomotive" ? rods : Array.Empty<string>());
            Assert.Equal(want.Order(), nodes.Where(Moving).Order());
        }
    }

    /// <summary>Each gunned file carries its traverse and gun meshes and marks the three rig points where
    /// <see cref="GeneratedModels"/> builds the gunner's site. No model but these and the career's battery has a rig, and that one has no site.</summary>
    [Fact]
    public void EachGunMarksItsRigWhereTheDefinitionHoldsIt()
    {
        foreach (string model in Gunned)
        {
            var (nodes, _) = Gltf(Path.Combine(GeneratedModels.Folder, model + ".glb.bin"));
            Assert.Contains("turret0", nodes);
            Assert.Contains("gun0", nodes);
            var rig = GeneratedModels.RigOf(model);
            Assert.NotNull(rig);
            byte[] bytes = File.ReadAllBytes(Path.Combine(GeneratedModels.Folder, model + ".glb.bin"));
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
        Assert.Null(GeneratedModels.RigOf("flak_battery")!.Site);
        Assert.All(GeneratedModels.Names.Where(n => !Gunned.Contains(GeneratedModels.BaseOf(n)) && GeneratedModels.BaseOf(n) != "flak_battery"),
            n => Assert.Null(GeneratedModels.RigOf(n)));
    }

    /// <summary>Each gun's site binds one standalone ai.zrd entry, each <c>*</c> of its NODES one optional digit. The battery
    /// and the flak car take the chapter AA gunner. The machine-gun nest takes the turret truck's row with a plane's .30.
    /// The four-barrel car takes the original's train gunner, held at 20 to 80 degrees. Every entry's PARTS are the site's <c>turret</c>, <c>gun</c> and <c>firepoint</c>.</summary>
    [ExtractedDataFact]
    public void EachGunSiteBindsItsGunner()
    {
        var defs = TurretDefs.Load(TestZrdr.Root);
        var shipped = defs.All.ToList();
        defs.AddNest(WeaponDefs.Load(TestZrdr.Root, null), PlaneStats.Load(TestZrdr.Root, AircraftSpec.DefaultPlane).GunRefireSeconds);
        Assert.Equal(shipped, defs.All.Take(shipped.Count));
        foreach (var (model, title) in new[] { ("flak_pit", "MSG_TUR_AAA"), ("mg_nest", "MSG_TUR_AAA"), ("fort_tower", "MSG_TUR_AAA"), ("flak_car", "MSG_TUR_AAA"), ("quad_car", "MSG_TUR_TRAIN") })
        {
            string site = GeneratedModels.RigOf(model)!.Site!;
            bool Takes(string pattern) => System.Text.RegularExpressions.Regex.IsMatch(site,
                "^" + System.Text.RegularExpressions.Regex.Escape(pattern.Replace("*", "\u0001")).Replace("\u0001", "\\d?") + "$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var def = Assert.Single(defs.All.Where(d => d.NodePatterns.Any(p => p.Count == 1 && Takes(p[0]))));
            Assert.Equal(title, def.Title);
            Assert.Equal(model is "mg_nest" or "fort_tower" ? "wep_130" : model == "quad_car" ? "wep_60" : "wep_27", def.WeaponName);
            Assert.Equal(("turret", "gun"), (def.YawNode, def.PitchNode));
            Assert.Equal(new[] { "firepoint" }, def.Firepoints);
            Assert.Null(def.YawMinDeg);
            if (model is "flak_pit" or "flak_car")
                Assert.Null(def.PitchMinDeg);
        }

        // The truck's arcs and spells under a plane's .30, and the rows it is made beside as they ship.
        var nest = defs.All[^1];
        var truck = shipped.Single(d => d.Title == "MSG_TUR_TRUCK");
        Assert.Equal(("wep_130", 0.1f, 0.1f, 500f), (nest.WeaponName, nest.FireRateMin, nest.FireRateMax, nest.DetectionRange));
        Assert.Equal((truck.InaccuracyDeg, truck.AttackMin, truck.AttackMax, truck.BoredMin, truck.BoredMax),
            (nest.InaccuracyDeg, nest.AttackMin, nest.AttackMax, nest.BoredMin, nest.BoredMax));
        Assert.Equal((-10f, 60f, "snd_30cal"), (nest.PitchMinDeg, nest.PitchMaxDeg, nest.CannonSound));
        Assert.Equal((1f, 750f, (string?)null), (truck.FireRateMin, truck.DetectionRange, truck.CannonSound));
        foreach (var (pattern, round) in new[] { ("maagun**", "wep_30"), ("aagun**", "wep_27") })
        {
            var row = shipped.Single(d => d.NodePatterns.Any(p => p[0] == pattern));
            Assert.Equal((round, 1f, 1.8f, 500f), (row.WeaponName, row.FireRateMin, row.FireRateMax, row.DetectionRange));
        }

        var train = defs.All.Single(d => d.Title == "MSG_TUR_TRAIN");
        Assert.Equal(20f, train.PitchMinDeg);
        Assert.Equal(80f, train.PitchMaxDeg);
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
