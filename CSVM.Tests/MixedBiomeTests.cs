using System.Linq;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>Biomes with features no shipped one of them has. Each feature is laid, holds its own rules, and shares no ground
/// with another. The rules are the feature's own tests', read off the solved world. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class MixedBiomeTests
{
    private readonly ITestOutputHelper _out;

    public MixedBiomeTests(ITestOutputHelper output) => _out = output;

    /// <summary>The Plains hold stone farmsteads with corn among their own settlements, and a forest round both.</summary>
    [Fact]
    public void ThePlainsHoldStoneFarmsCornAndAForest()
    {
        var g = MixedBiomes.Plains.Value;
        Assert.Contains(g.Farms, f => f.Yard != null && f.Models.Any(m => GeneratedModels.BaseOf(m.Name) == "bank_barn"));
        Assert.Contains(g.Farms, f => f.Fields.Any(p => p.Crop == GeneratedFarms.Crop.Corn));
        Assert.NotEmpty(g.Settlements);
        GeneratedFarmsTests.Check(g, _out, 24f);
        SharedForestTests.AssertClear(g, _out, 4);
        MixedBiomes.AssertApart(g, _out, 20);
    }

    /// <summary>The desert holds coal towns, lumber camps and hideouts among settlements, and a forest that clears them all.</summary>
    [Fact]
    public void TheDesertHoldsCoalTownsCampsHideoutsAndAForest()
    {
        var g = MixedBiomes.Desert.Value;
        Assert.Empty(g.ValleyLines);
        Assert.NotEmpty(g.CoalTowns);
        Assert.Contains(g.Camps, c => c.Strip != null);
        Assert.Contains(g.Camps, c => c.Strip == null);
        Assert.Contains(g.Settlements, s => s.Kind == GeneratedSettlements.Barn);
        GeneratedCoalTownsTests.Check(g, _out);
        SharedTownsTests.AssertClear(g);
        OpenGroundCampsTests.Check(g, _out, 8f);
        SharedForestTests.AssertClear(g, _out, 4);
        MixedBiomes.AssertApart(g, _out, 20);
    }

    /// <summary>The islands hold stone farmsteads along section lines, and hideouts with a strip.</summary>
    [Fact]
    public void TheIslandsHoldFarmsAndHideouts()
    {
        var g = MixedBiomes.Islands.Value;
        Assert.True(g.Farms.Count(f => f.Yard != null) > 4);
        Assert.Contains(g.Camps, c => c.Strip != null);
        GeneratedFarmsTests.Check(g, _out, 16f);
        OpenGroundCampsTests.Check(g, _out, 8f);
        MixedBiomes.AssertApart(g, _out, 20);
        // The jungle keeps off the fields, lanes and yards.
        var mask = GeneratedWorld.DensityMask(g);
        Assert.All(g.Farms.SelectMany(f => f.Plots), p => Assert.Equal(0, mask.TexelAt(p.Middle.X, p.Middle.Y)));
    }

    /// <summary>The desert holds the breaks and their river. Its tracks ford it, a rail runs in the same world, and the town
    /// road crosses on a trestle.</summary>
    [Fact]
    public void TheDesertHoldsTheBreaksRiverAndItsTrestle()
    {
        var g = MixedBiomes.Solve("desert", MixedBiomes.RiverMix(), 2);
        Assert.NotNull(g.Lines?.River);
        Assert.NotNull(g.Lines!.Rail);
        Assert.Single(g.Trestles);
        GeneratedDescentsTests.AssertWays(g);
        GeneratedDescentsTests.AssertFords(g);
        GeneratedTrestlesTests.AssertCrosses(g);
        GeneratedTrestlesTests.AssertStands(g);
    }

    /// <summary>The mixes hold the same rules on other seeds.</summary>
    [Theory]
    [InlineData("plains")]
    [InlineData("desert")]
    [InlineData("islands")]
    [Trait("Tier", "Release")]
    public void ManySeedsHoldTheRules(string biome)
    {
        var profile = biome switch { "plains" => MixedBiomes.PlainsMix(), "islands" => MixedBiomes.IslandsMix(), _ => MixedBiomes.Patched(MixedBiomes.Crowded(biome)) };
        foreach (int seed in Enumerable.Range(1, 8))
        {
            var g = MixedBiomes.Solve(biome, profile, seed);
            if (g.Farms.Any(f => f.Fields.Any()))
                GeneratedFarmsTests.Check(g, _out, 16f);
            OpenGroundCampsTests.Check(g, _out, 8f);
            if (ForestCover.Of(g) != null)
                SharedForestTests.AssertClear(g, _out, 2);
            MixedBiomes.AssertApart(g, _out, 0);
        }
    }
}
