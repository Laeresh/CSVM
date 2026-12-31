using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The catalogue's kits (<see cref="GeneratedKits"/>), and the pictures the generated models name, checked against the files in <c>data/generated_models</c>.
/// The engine only warns on a missing one, or draws another picture without a word. The effects' sprites are in <see cref="GeneratedEffectsTests"/>.</summary>
[Trait("Tier", "Quick")]
public class GeneratedCatalogueTests
{
    /// <summary>Each material of each model has one picture: a baked atlas, whose standing one has a normal map, or a
    /// tiling PNG.</summary>
    [Fact]
    public void EveryMaterialHasItsPicture()
    {
        foreach (string model in GeneratedModels.Names)
        {
            string[] stems = Materials(model, _ => true);
            Assert.NotEmpty(stems);
            foreach (string stem in stems)
            {
                bool baked = Exists(stem + ".jpg.bin");
                Assert.True(baked != Exists(stem + ".png.bin"), $"{model}: {stem} has no picture, or two");
                Assert.True(!baked || stem.EndsWith("_wreck", StringComparison.Ordinal) || Exists(stem + "_n.jpg.bin"), $"{model}: {stem} has no normal map");
            }
        }
    }

    /// <summary>A derelict's wreck is its intact model's, and each material of that but <c>char</c> has the derelict paint
    /// the engine looks up by file.</summary>
    [Fact]
    public void EveryDerelictWreckHasItsPaint()
    {
        string[] derelicts = GeneratedModels.Names.Where(n => n.EndsWith("_derelict", StringComparison.Ordinal)).ToArray();
        Assert.Equal(4, derelicts.Length);
        foreach (string model in derelicts)
        {
            string[] stems = Materials(GeneratedModels.BaseOf(model), n => n.StartsWith("wreck", StringComparison.Ordinal) || n.StartsWith("debris", StringComparison.Ordinal));
            Assert.True(stems.Length > 1, model);
            Assert.All(stems.Where(s => s != "char"), s => Assert.True(Exists(s + "_derelict.png.bin"), $"{model}: {s}"));
        }
    }

    /// <summary>Every kit's models are in the catalogue with a footprint, and a farmstead on the survey grid can stand derelict.
    /// Every kit is named by a shipped profile, each of whose names the parse has checked against these tables.</summary>
    [Fact]
    public void EveryKitsModelsAreInTheCatalogueWithAFootprint()
    {
        var kits = GeneratedKits.Groups.ToDictionary(k => k.Key, k => k.Value.Select(p => p.Model));
        foreach (var (name, kit) in GeneratedKits.YardFarms)
            kits[name] = kit.Models.SelectMany(m => new[] { m, m + "_derelict" });
        foreach (var (name, kit) in GeneratedKits.YardCamps)
            kits[name] = kit.Select(p => p.Model);
        foreach (var (name, model) in GeneratedKits.Barns)
            kits[name] = new[] { model };
        foreach (var (name, kit) in GeneratedKits.StreetTowns)
            kits[name] = kit.Models;
        foreach (var (name, kit) in GeneratedKits.CoalTowns)
            kits[name] = kit.Models;
        foreach (var (name, models) in kits)
        {
            Assert.NotEmpty(models);
            Assert.All(models, m => Assert.True(GeneratedModels.Names.Contains(m) && GeneratedModels.FootingOf(m) != null, $"{name}: {m}"));
        }
        Assert.All(GeneratedKits.Hideouts.Values, kit => Assert.Contains(kit, p => p.Model == "plane_shelter"));

        var named = BiomeProfile.Known.Select(b => BiomeProfile.Named(b)!).SelectMany(p => new[]
        {
            p.Settlements.FarmKits, p.Settlements.BaseKits, p.Settlements.TownKits, p.Settlements.BarnKits, p.CoalTowns.Kits, p.Farms.Kits,
            p.Camps.CampKits, p.Camps.HideoutKits,
        }).SelectMany(k => k.Keys).Concat(GeneratedKits.CoalTowns.Values.Select(k => k.Mine));
        Assert.Equal(kits.Keys.Order(), named.Order());
    }

    /// <summary>One kit is picked with no draw. Two come by their shares with one draw each, and equal shares pick what a
    /// uniform integer draw picks.</summary>
    [Fact]
    public void AKitIsPickedByItsShare()
    {
        var kits = new Dictionary<string, int> { ["a"] = 0, ["b"] = 1, ["c"] = 2 };
        Dictionary<string, double> Shares(params double[] shares) => shares.Select((s, i) => (s, i)).ToDictionary(p => "abc"[p.i].ToString(), p => p.s);
        Assert.Equal(1, GeneratedKits.Pick(kits, new Dictionary<string, double> { ["b"] = 0.2 }, null!));

        var rng = new Random(7);
        int first = Enumerable.Range(0, 10000).Count(_ => GeneratedKits.Pick(kits, Shares(3, 1), rng) == 0);
        Assert.InRange(first, 7300, 7700);

        var (shared, whole) = (new Random(11), new Random(11));
        Assert.All(Enumerable.Range(0, 10000), _ => Assert.Equal(whole.Next(3), GeneratedKits.Pick(kits, Shares(1, 1, 1), shared)));
    }

    /// <summary>Whether <paramref name="model"/>'s standing picture is a baked atlas.</summary>
    internal static bool Baked(string model) => Materials(model, n => n == "near0" || n == "unlit").Any(s => Exists(s + ".jpg.bin"));

    /// <summary>The box round the nodes of <paramref name="model"/>'s file that <paramref name="nodes"/> takes, in the model's frame.</summary>
    internal static Aabb Box(string model, Func<string, bool> nodes)
    {
        using var doc = Gltf(model);
        var root = doc.RootElement;
        Vector3 Corner(JsonElement accessor, string end) =>
            new(accessor.GetProperty(end)[0].GetSingle(), accessor.GetProperty(end)[1].GetSingle(), accessor.GetProperty(end)[2].GetSingle());
        return root.GetProperty("nodes").EnumerateArray().Where(n => n.TryGetProperty("mesh", out _) && nodes(n.GetProperty("name").GetString()!))
            .SelectMany(n => root.GetProperty("meshes")[n.GetProperty("mesh").GetInt32()].GetProperty("primitives").EnumerateArray())
            .Select(p => root.GetProperty("accessors")[p.GetProperty("attributes").GetProperty("POSITION").GetInt32()])
            .Select(a => new Aabb(Corner(a, "min"), Corner(a, "max") - Corner(a, "min"))).Aggregate((a, b) => a.Merge(b));
    }

    private static bool Exists(string file) => File.Exists(Path.Combine(GeneratedModels.Folder, file));

    // The picture stems the file's nodes of these names draw, hulls aside.
    private static string[] Materials(string model, Func<string, bool> nodes)
    {
        using var doc = Gltf(model);
        var root = doc.RootElement;
        return root.GetProperty("nodes").EnumerateArray().Where(n => n.TryGetProperty("mesh", out _) && nodes(n.GetProperty("name").GetString()!))
            .SelectMany(n => root.GetProperty("meshes")[n.GetProperty("mesh").GetInt32()].GetProperty("primitives").EnumerateArray())
            .Select(p => root.GetProperty("materials")[p.GetProperty("material").GetInt32()].GetProperty("name").GetString()!.Split('.')[0])
            .Where(m => m != "collision").Distinct().ToArray();
    }

    private static JsonDocument Gltf(string model)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(GeneratedModels.Folder, model + ".glb.bin"));
        return JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
    }
}
