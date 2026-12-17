using CSVM.Session.Career;
using Xunit;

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
