using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The committed land list reads back to the metre. A measured chapter keeps only its land
/// candidates, and an unmeasured one keeps them all.</summary>
public class CareerLandSitesTests
{
    [Fact]
    [Trait("Tier", "Quick")]
    public void Write_ThenParse_KeepsEachLandPointToTheMetre()
    {
        var land = new[] { new GroundCandidate(10.4f, -20.6f, 300f, "a"), new GroundCandidate(-5f, 7f, 300f, "b") };
        string json = CareerLandSites.Write(new Dictionary<string, IEnumerable<GroundCandidate>> { ["C3"] = land });

        Assert.Equal("{\"C3\":[[-5,7],[10,-21]]}\n", json);
        Assert.True(CareerLandSites.Parse(json).Knows("c3"));
    }

    [Fact]
    [Trait("Tier", "Quick")]
    public void OnLand_KeepsAMeasuredChaptersLandCandidates_AndLeavesAnUnmeasuredChapterWhole()
    {
        var catalogue = SiteCatalogue.Build(AiNets.Load(TestZrdr.Fixture("ainets")), new SpawnPoint[0], new ZeppelinSite[0]);
        var first = catalogue.GroundCandidates[0];
        var sites = CareerLandSites.Parse(CareerLandSites.Write(new Dictionary<string, IEnumerable<GroundCandidate>> { ["C3"] = new[] { first } }));

        Assert.Equal(new[] { first }, sites.OnLand("C3", catalogue).GroundCandidates.ToArray());
        Assert.Equal(catalogue.Routes, sites.OnLand("C3", catalogue).Routes);
        Assert.Same(catalogue, sites.OnLand("C4", catalogue));
        Assert.Same(catalogue, CareerLandSites.None.OnLand("C3", catalogue));
    }
}
