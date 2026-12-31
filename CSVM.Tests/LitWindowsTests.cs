using System.IO;
using System.Linq;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The houses' lit windows at dusk and night: the panes files beside the models and the seeded share.</summary>
[Trait("Tier", "Quick")]
public class LitWindowsTests
{
    private static readonly string[] Lit =
    {
        "house", "store_a", "store_b", "store_c", "town_house_a", "town_house_b", "company_house", "company_house_2",
        "company_house_3", "company_store", "church", "depot", "farmhouse", "farmhouse_2", "bunkhouse", "cookhouse", "control_tower",
        "transit_shed", "harbour_crane", "freighter", "fort_barracks",
    };

    /// <summary>Every window kit has panes of four corners each, and its derelict twin has none.</summary>
    [Fact]
    public void EveryWindowKitHasPanesAndTheDerelictNone()
    {
        foreach (string name in Lit)
        {
            var windows = GeneratedModels.ParseWindows(File.ReadAllText(Path.Combine(GeneratedModels.Folder, name + ".panes.json")));
            Assert.True(windows.Length > 0 && windows.All(w => w.Length > 0 && w.All(q => q.Length == 4)), name);
        }

        Assert.False(File.Exists(Path.Combine(GeneratedModels.Folder, "house_derelict.panes.json")));
    }

    /// <summary>A house's light is the same at the same place, and about the lit share of houses burn one.</summary>
    [Fact]
    public void TheSeededShareIsStable()
    {
        var at = new Vector3(-5655f, 215f, -5610f);
        Assert.Equal(GeneratedModels.WindowLight(at), GeneratedModels.WindowLight(at));
        int lit = Enumerable.Range(0, 2000).Count(i => GeneratedModels.WindowLight(new Vector3(i * 37f, 0f, i * -53f)) != null);
        Assert.InRange(lit, 1000, 1400);
    }
}
