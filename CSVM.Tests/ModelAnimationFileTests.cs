using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Mech3;
using Xunit;

namespace CSVM.Tests;

/// <summary>A generated model's animations as its file carries them, read without the engine. The
/// <c>hinge_box.py</c> fixture carries one, and a model that authors none carries none.</summary>
[Trait("Tier", "Quick")]
public class ModelAnimationFileTests
{
    /// <summary>The fixture's flap stands on its hinge at rest, and <c>open</c> turns it over 2 s.</summary>
    [Fact]
    public void TheFixtureCarriesItsActionOnTheHingedPart()
    {
        using var doc = Json("hinge_box");
        var nodes = doc.RootElement.GetProperty("nodes").EnumerateArray().ToList();
        int flap = nodes.FindIndex(n => n.GetProperty("name").GetString() == "flap");
        Assert.True(flap >= 0);
        Assert.Equal(new[] { 0f, 1f, 1f }, nodes[flap].GetProperty("translation").EnumerateArray().Select(v => v.GetSingle()));
        Assert.False(nodes[flap].TryGetProperty("rotation", out _));

        var open = Assert.Single(doc.RootElement.GetProperty("animations").EnumerateArray());
        Assert.Equal("open", open.GetProperty("name").GetString());
        var channel = Assert.Single(open.GetProperty("channels").EnumerateArray());
        Assert.Equal(flap, channel.GetProperty("target").GetProperty("node").GetInt32());
        Assert.Equal("rotation", channel.GetProperty("target").GetProperty("path").GetString());
        int input = open.GetProperty("samplers")[channel.GetProperty("sampler").GetInt32()].GetProperty("input").GetInt32();
        var times = doc.RootElement.GetProperty("accessors")[input];
        Assert.Equal((0f, 2f), (times.GetProperty("min")[0].GetSingle(), times.GetProperty("max")[0].GetSingle()));
    }

    /// <summary>A model that authors no action writes no animation, and every node stands at the model's origin.</summary>
    [Theory]
    [InlineData("cargo_hull")]
    [InlineData("chicago")]
    public void AModelWithNoActionCarriesNone(string model)
    {
        using var doc = Json(model);
        Assert.False(doc.RootElement.TryGetProperty("animations", out _));
        Assert.All(doc.RootElement.GetProperty("nodes").EnumerateArray().Where(n => n.TryGetProperty("mesh", out _)),
            n => Assert.False(n.TryGetProperty("translation", out _) || n.TryGetProperty("rotation", out _), n.GetProperty("name").GetString()));
    }

    private static JsonDocument Json(string model)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(GeneratedModels.Folder, model + ".glb.bin"));
        return JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
    }
}
