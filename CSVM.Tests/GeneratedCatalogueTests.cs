using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Mech3;
using Xunit;

namespace CSVM.Tests;

/// <summary>The pictures the generated models name, checked against the files in <c>data/generated_models</c>.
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

    /// <summary>Whether <paramref name="model"/>'s standing picture is a baked atlas.</summary>
    internal static bool Baked(string model) => Materials(model, n => n == "near0" || n == "unlit").Any(s => Exists(s + ".jpg.bin"));

    private static bool Exists(string file) => File.Exists(Path.Combine(GeneratedModels.Folder, file));

    // The picture stems the file's nodes of these names draw, hulls aside.
    private static string[] Materials(string model, Func<string, bool> nodes)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(GeneratedModels.Folder, model + ".glb.bin"));
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
        var root = doc.RootElement;
        return root.GetProperty("nodes").EnumerateArray().Where(n => n.TryGetProperty("mesh", out _) && nodes(n.GetProperty("name").GetString()!))
            .SelectMany(n => root.GetProperty("meshes")[n.GetProperty("mesh").GetInt32()].GetProperty("primitives").EnumerateArray())
            .Select(p => root.GetProperty("materials")[p.GetProperty("material").GetInt32()].GetProperty("name").GetString()!.Split('.')[0])
            .Where(m => m != "collision").Distinct().ToArray();
    }
}
