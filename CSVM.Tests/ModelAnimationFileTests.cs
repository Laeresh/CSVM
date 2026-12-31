using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Generated;
using Xunit;

namespace CSVM.Tests;

/// <summary>A generated model's animations as its file carries them, read without the engine. The
/// <c>hinge_box.py</c> fixture carries one on two parts, a zeppelin one per crane, and a model that authors none carries none.</summary>
[Trait("Tier", "Quick")]
public class ModelAnimationFileTests
{
    /// <summary>The fixture's flaps stand on their hinges at rest, and the one action <c>open</c> turns both over 2 s.</summary>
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
        var channels = open.GetProperty("channels").EnumerateArray().ToList();
        int flap2 = nodes.FindIndex(n => n.GetProperty("name").GetString() == "flap2");
        Assert.Equal(new[] { flap, flap2 }, channels.Select(c => c.GetProperty("target").GetProperty("node").GetInt32()).Order());
        Assert.All(channels, c => Assert.Equal("rotation", c.GetProperty("target").GetProperty("path").GetString()));
        var channel = channels[0];
        int input = open.GetProperty("samplers")[channel.GetProperty("sampler").GetInt32()].GetProperty("input").GetInt32();
        var times = doc.RootElement.GetProperty("accessors")[input];
        Assert.Equal((0f, 2f), (times.GetProperty("min")[0].GetSingle(), times.GetProperty("max")[0].GetSingle()));
    }

    /// <summary>A crane's action moves its arm, its hoist and its door's leaves; a hangar bay's moves its two leaves,
    /// each on its hinge. Every other part stands at the model's origin.</summary>
    [Theory]
    [InlineData("cargo_hull", "crane_side", "crane_stern", "crane_trapeze")]
    [InlineData("chicago", "bay_doors", "crane_side", "open_hangar0")]
    [InlineData("echo", "crane_trapeze", "open_hangar0")]
    [InlineData("imperial", "crane_trapeze", "open_hangar0", "open_hangar1")]
    public void AZeppelinCarriesOneActionPerCrane(string model, params string[] actions)
    {
        using var doc = Json(model);
        var nodes = doc.RootElement.GetProperty("nodes").EnumerateArray().ToList();
        var animations = doc.RootElement.GetProperty("animations").EnumerateArray().ToList();
        Assert.Equal(actions, animations.Select(a => a.GetProperty("name").GetString()).Order());
        var moved = animations.SelectMany(a => a.GetProperty("channels").EnumerateArray()
            .Select(c => (Action: a.GetProperty("name").GetString()!, Node: nodes[c.GetProperty("target").GetProperty("node").GetInt32()].GetProperty("name").GetString()!))).ToList();
        Assert.All(moved, m => Assert.True(m.Action == "bay_doors" ? m.Node.StartsWith("bay_door", StringComparison.Ordinal)
            : m.Action.StartsWith("open_", StringComparison.Ordinal) ? m.Node.StartsWith(m.Action["open_".Length..] + "_door_", StringComparison.Ordinal)
            : m.Node == m.Action + "_arm" || m.Node == m.Action + "_hoist" || m.Node.StartsWith(m.Action + "_door_", StringComparison.Ordinal), $"{m.Action} moves {m.Node}"));
        Assert.All(nodes.Where(n => n.TryGetProperty("mesh", out _) && !moved.Any(m => m.Node == n.GetProperty("name").GetString())
                && !n.GetProperty("name").GetString()!.StartsWith("col_", StringComparison.Ordinal)),
            n => Assert.False(n.TryGetProperty("translation", out _) || n.TryGetProperty("rotation", out _), n.GetProperty("name").GetString()));
    }

    /// <summary>Each of Stonewall's batteries is one 4 s action that swings its three doors and runs its three guns out.
    /// It moves nothing else.</summary>
    [Fact]
    public void EachBatteryDeploysItsDoorsAndGunsInOneAction()
    {
        using var doc = Json("stonewall");
        var nodes = doc.RootElement.GetProperty("nodes").EnumerateArray().Select(n => n.GetProperty("name").GetString()).ToList();
        var animations = doc.RootElement.GetProperty("animations").EnumerateArray()
            .Where(a => a.GetProperty("name").GetString()!.StartsWith("deploy_", StringComparison.Ordinal)).ToList();
        Assert.Equal(new[] { "deploy_lbattery1", "deploy_rbattery1" }, animations.Select(a => a.GetProperty("name").GetString()).Order(StringComparer.Ordinal));
        foreach (var animation in animations)
        {
            char side = animation.GetProperty("name").GetString()!["deploy_".Length];
            var moved = animation.GetProperty("channels").EnumerateArray()
                .Select(c => $"{nodes[c.GetProperty("target").GetProperty("node").GetInt32()]} {c.GetProperty("target").GetProperty("path").GetString()}");
            var wanted = Enumerable.Range(1, 3).SelectMany(k => new[] { $"{side}broad{k} translation", $"{side}broad{k}_door rotation" });
            Assert.Equal(wanted.Order(StringComparer.Ordinal), moved.Order(StringComparer.Ordinal));
            float end = animation.GetProperty("samplers").EnumerateArray()
                .Max(s => doc.RootElement.GetProperty("accessors")[s.GetProperty("input").GetInt32()].GetProperty("max")[0].GetSingle());
            Assert.Equal(4f, end, 0.01f);
        }
    }

    /// <summary>A trapeze in a hangar bay rises straight into it, and the one action shuts that bay's own leaves after it.</summary>
    [Theory]
    [InlineData("legacy")]
    [InlineData("paladin")]
    [InlineData("san_jacinto")]
    [InlineData("river")]
    [InlineData("zephir")]
    [InlineData("zodiac")]
    public void ATrapezeInAHangarBayShutsItsLeaves(string model)
    {
        using var doc = Json(model);
        var nodes = doc.RootElement.GetProperty("nodes").EnumerateArray().Select(n => n.GetProperty("name").GetString()).ToList();
        string[] Moved(string action) => doc.RootElement.GetProperty("animations").EnumerateArray()
            .Single(a => a.GetProperty("name").GetString() == action).GetProperty("channels").EnumerateArray()
            .Select(c => $"{nodes[c.GetProperty("target").GetProperty("node").GetInt32()]} {c.GetProperty("target").GetProperty("path").GetString()}")
            .Order(StringComparer.Ordinal).ToArray();
        string[] leaves = { "hangar1_door_l rotation", "hangar1_door_r rotation" };
        Assert.Equal(leaves.Prepend("crane_trapeze_arm translation"), Moved("crane_trapeze"));
        Assert.Equal(leaves, Moved("open_hangar1"));
    }

    /// <summary>A model that authors no action writes no animation, and every node stands at the model's origin.</summary>
    [Theory]
    [InlineData("viaduct_starling")]
    public void AModelWithNoActionCarriesNone(string model)
    {
        using var doc = Json(model);
        Assert.False(doc.RootElement.TryGetProperty("animations", out _));
        Assert.All(doc.RootElement.GetProperty("nodes").EnumerateArray().Where(n => n.TryGetProperty("mesh", out _)),
            n => Assert.False(n.TryGetProperty("translation", out _) || n.TryGetProperty("rotation", out _), n.GetProperty("name").GetString()));
    }

    /// <summary>A co-op world event names a hull animation by its index. Two machines reading one file in any order agree on
    /// every index, and the index names one animation each.</summary>
    [Theory]
    [InlineData("stonewall")]
    [InlineData("chicago")]
    [InlineData("cargo_hull")]
    public void AnAnimationsIndexIsTheSameOnBothEnds(string model)
    {
        using var doc = Json(model);
        var names = doc.RootElement.GetProperty("animations").EnumerateArray().Select(a => a.GetProperty("name").GetString()!).ToList();
        var reversed = Enumerable.Reverse(names).ToList();
        Assert.All(names, n => Assert.Equal(ModelAnimations.IndexIn(names, n), ModelAnimations.IndexIn(reversed, n)));
        Assert.Equal(Enumerable.Range(0, names.Count), names.Select(n => ModelAnimations.IndexIn(names, n)).Order());
        Assert.Equal(-1, ModelAnimations.IndexIn(names, "no_such_action"));
    }

    private static JsonDocument Json(string model)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(GeneratedModels.Folder, model + ".glb.bin"));
        return JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
    }
}
