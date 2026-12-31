using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's own flak battery (<see cref="FlakBattery"/>) read off its generator and file without the engine.</summary>
[Trait("Tier", "Quick")]
public class FlakBatteryTests
{
    private static readonly string Models = Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_models");

    /// <summary>The engine's rig repeats the generator's pivots, and the file's gun reaches the muzzle, so neither copy drifts.</summary>
    [Fact]
    public void TheRigMatchesTheGeneratorAndTheFile()
    {
        var rig = GeneratedModels.RigOf(FlakBattery.Model);
        Assert.NotNull(rig);
        string line = File.ReadLines(Path.Combine(Models, "farm_town.py")).Single(l => l.StartsWith("FLAK_TURRET, FLAK_GUN, FLAK_MUZZLE", StringComparison.Ordinal));
        float[] at = Regex.Matches(line, @"-?\d+\.\d+").Select(m => float.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(new[] { rig!.Yaw.X, rig.Yaw.Y, rig.Yaw.Z, rig.Pitch.X, rig.Pitch.Y, rig.Pitch.Z, rig.Muzzle.X, rig.Muzzle.Y, rig.Muzzle.Z }, at);

        byte[] bytes = File.ReadAllBytes(Path.Combine(Models, "models", FlakBattery.Model + ".glb.bin"));
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
        var root = doc.RootElement;
        var nodes = root.GetProperty("nodes").EnumerateArray().ToArray();
        Assert.Contains(nodes, n => n.GetProperty("name").GetString() == "turret0");
        var gun = nodes.Single(n => n.GetProperty("name").GetString() == "gun0");
        Assert.False(gun.TryGetProperty("translation", out _), "the gun mesh stands unmoved in the model's frame");
        float tip = root.GetProperty("meshes")[gun.GetProperty("mesh").GetInt32()].GetProperty("primitives").EnumerateArray()
            .Min(p => root.GetProperty("accessors")[p.GetProperty("attributes").GetProperty("POSITION").GetInt32()].GetProperty("min")[2].GetSingle());
        Assert.Equal(rig.Muzzle.Z, tip, 2);
    }

    /// <summary>Each battery number up to two digits has a root name of its own, which <c>aagun**</c> matches.</summary>
    [Fact]
    public void EveryBatteryHasItsOwnRootName()
    {
        var names = Enumerable.Range(0, 100).Select(FlakBattery.RootName).ToArray();
        Assert.Equal(100, names.Distinct().Count());
        Assert.All(names, n => Assert.Matches("^aagun[0-9][0-9]$", n));
    }
}
