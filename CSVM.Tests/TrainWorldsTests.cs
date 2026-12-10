using System.IO;
using System.Linq;
using CSVM.Mech3;
using CSVM.Session.Career;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The worlds a train job may fly (<see cref="TrainWorlds"/>), read without solving.</summary>
[Trait("Tier", "Quick")]
public class TrainWorldsTests
{
    /// <summary>Each biome with a rail lists worlds, every one inside the table's seeds; the islands and an unknown biome list none.</summary>
    [Fact]
    public void EachRailedBiomeListsWorlds()
    {
        foreach (string biome in new[] { "appalachia", "plains", "desert" })
        {
            Assert.NotEmpty(TrainWorlds.WorldsOf(biome));
            Assert.All(TrainWorlds.WorldsOf(biome), w => Assert.InRange(w.Seed, 1, TrainWorlds.Seeds));
        }
        Assert.Empty(TrainWorlds.WorldsOf("islands"));
        Assert.Empty(TrainWorlds.WorldsOf("nowhere"));
    }
}

/// <summary>The worlds a train job may fly (<see cref="TrainWorlds"/>), against solved grids. Engine-free; 120 solves, so release tier.</summary>
[Trait("Tier", "Release")]
public class TrainWorldsSolvedTests
{
    private readonly ITestOutputHelper _out;

    public TrainWorldsSolvedTests(ITestOutputHelper output) => _out = output;

    /// <summary>For each row of the table, the listed seeds are exactly those of 1 to <see cref="TrainWorlds.Seeds"/> whose solved
    /// world gives a train a route. On drift the fresh rows print as code, to paste over the table.</summary>
    [Fact]
    public void TheTableListsEveryRoutedWorld()
    {
        bool drift = false;
        foreach (var (biome, coast) in TrainWorlds.Rows.ToList())
        {
            var tiles = SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, biome + ".json")), BiomeProfile.Named(biome)!);
            var routed = Enumerable.Range(1, TrainWorlds.Seeds)
                .Where(seed => GeneratedWorld.Solve(tiles, seed, coast: coast) is { } grid && Train.Route(grid, (ulong)seed) != null).ToList();
            var listed = TrainWorlds.WorldsOf(biome).Where(w => w.Coast == coast).Select(w => w.Seed).ToList();
            drift |= !routed.SequenceEqual(listed);
            _out.WriteLine($"        (\"{biome}\", {(coast ? "true" : "false")}, new[] {{ {string.Join(", ", routed)} }}),");
        }
        Assert.False(drift, "the table differs from the solved worlds; paste the printed rows over TrainWorlds' table");
    }
}
