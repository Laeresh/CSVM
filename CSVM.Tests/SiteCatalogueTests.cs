using System.IO;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The site catalogue over the committed reader fixtures. Fixed nets become routes and
/// ground candidates, and a net carried by a trailer is dropped. A mission scope adds its player
/// start and its zeppelins, and a missing file adds nothing.</summary>
public class SiteCatalogueTests
{
    [Fact]
    public void Build_KeepsOnlyFixedNetsAsRoutes()
    {
        var catalogue = SiteCatalogue.Build(AiNets.Load(TestZrdr.Fixture("ainets")), new SpawnPoint[0], new ZeppelinSite[0]);

        // Nets 5, 11 and 13 carry a trailer (player, index-only, a zeppelin); 7 and 9 are fixed.
        Assert.Equal(new[] { 7, 9 }, catalogue.Routes.Select(r => r.NetId).ToArray());
        Assert.Equal("TestTrailerless", catalogue.Routes[0].Net);
        Assert.Equal(28.28f, catalogue.Routes[0].Length, 2);
        Assert.Equal(150f, catalogue.Routes[1].Length, 3);
    }

    [Fact]
    public void Build_CollapsesGroundCandidatesPerCell()
    {
        var catalogue = SiteCatalogue.Build(AiNets.Load(TestZrdr.Fixture("ainets")), new SpawnPoint[0], new ZeppelinSite[0]);

        // Every fixed-net point lies in the 400 m cell at the origin, so one candidate stands.
        var candidate = Assert.Single(catalogue.GroundCandidates);
        Assert.Equal(new GroundCandidate(10f, 20f, 250f, "TestTrailerless"), candidate);
    }

    [Fact]
    public void Queries_MeasureOnTheGroundPlane()
    {
        var catalogue = SiteCatalogue.Build(AiNets.Load(TestZrdr.Fixture("ainets")), new SpawnPoint[0], new ZeppelinSite[0]);

        // Height is ignored: a centre 5 km up still finds both routes within 200 m.
        Assert.Equal(2, catalogue.RoutesNear(new Vector3(30f, 5000f, 20f), 200f).Count());
        Assert.Empty(catalogue.RoutesNear(new Vector3(3000f, 0f, 0f), 200f));
        Assert.Single(catalogue.CandidatesNear(new Vector3(0f, 0f, 0f), 50f));
        Assert.Empty(catalogue.CandidatesNear(new Vector3(0f, 0f, 0f), 10f));
    }

    [Fact]
    public void Harvest_AddsMissionStartsAndZeppelins()
    {
        string mission = TestData.TempDir();
        File.WriteAllText(
            Path.Combine(mission, "objectives.zrd.json"),
            "[[\"PLAYER_INIT\", [0, [1000.0, 300.0, -2000.0], [0.0, 90.0, 0.0], 0.8, 300.0]]]");

        var catalogue = SiteCatalogue.Harvest(
            TestZrdr.Fixture("ainets"),
            new[] { ("M01", TestZrdr.Folder(mission)), ("M02", TestZrdr.Fixture("zeppelins")) });

        var spawn = Assert.Single(catalogue.Spawns);
        Assert.Equal(new Vector3(1000f, 300f, -2000f), spawn.Position);
        Assert.Equal(90f, spawn.HeadingDeg);
        Assert.Equal(2, catalogue.Zeppelins.Count);
        Assert.Equal(new Vector3(-100f, 450f, 200f), catalogue.Zeppelins[0].Position);
        Assert.Equal(2, catalogue.Routes.Count);
    }

    /// <summary>What each chapter yields from the install, over its campaign missions: routes,
    /// ground candidates, mission starts and zeppelin starts. The phase 1 chapter is chosen on it.</summary>
    [ExtractedDataFact]
    public void Harvest_OfEachChapterOverItsCampaignMissions()
    {
        var missions = CampaignSequence.Load(TestZrdr.Root);
        var census = missions
            .GroupBy(m => m.ChapterFolder.ToUpperInvariant())
            .OrderBy(g => g.Key, System.StringComparer.Ordinal)
            .Select(g =>
            {
                var c = SiteCatalogue.Harvest(TestZrdr.Chapter(g.Key), g.Select(m => (m.MissionFolder, TestZrdr.Mission(g.Key, m.MissionFolder.ToUpperInvariant()))));
                return $"{g.Key}: {g.Count()} missions, {c.Routes.Count} routes, {c.GroundCandidates.Count} ground, {c.Spawns.Count} starts, {c.Zeppelins.Count} zeppelins";
            })
            .ToList();

        Assert.Equal(
            new[]
            {
                "C1: 3 missions, 24 routes, 131 ground, 3 starts, 2 zeppelins",
                "C1B: 1 missions, 19 routes, 100 ground, 1 starts, 2 zeppelins",
                "C1C: 1 missions, 10 routes, 102 ground, 1 starts, 3 zeppelins",
                "C2: 4 missions, 21 routes, 107 ground, 4 starts, 3 zeppelins",
                "C2B: 1 missions, 8 routes, 98 ground, 1 starts, 2 zeppelins",
                "C3: 5 missions, 16 routes, 122 ground, 5 starts, 6 zeppelins",
                "C4: 5 missions, 17 routes, 135 ground, 5 starts, 7 zeppelins",
                "C5: 4 missions, 26 routes, 194 ground, 4 starts, 9 zeppelins",
            },
            census);
    }

    /// <summary>Why a career strike copies its targets rather than spawning library models. Every
    /// Hawaii model fit for one (AA guns, camp buildings, trucks) is placed world content. The one
    /// spare fuel tank is a library root, and it has no damage definition.</summary>
    [ExtractedDataFact]
    public void TheHawaiiTargetModels_ArePlacedWorldContent()
    {
        var gamez = GameZ.Load(CSVM.Extraction.SessionPaths.ChapterGamez(TestData.ExtractedRoot!, "C3"));
        var rx = new System.Text.RegularExpressions.Regex("^(aagun|unit|u_camp|trucker|t_truck)\\d", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var models = gamez.Nodes.Where(n => rx.IsMatch(n.Name)).ToList();

        Assert.Equal(50, models.Count);
        Assert.All(models, n => Assert.True(gamez.IsPlaced(n) && !gamez.IsLibraryRoot(n), n.Name));
        Assert.True(gamez.IsLibraryRoot(gamez.FindByName("fueltank")!));
    }

    [Fact]
    public void Harvest_OfEmptyScopesIsEmpty()
    {
        var catalogue = SiteCatalogue.Harvest(TestZrdr.Folder(TestData.TempDir()), new[] { ("M01", TestZrdr.Folder(TestData.TempDir())) });

        Assert.Empty(catalogue.Routes);
        Assert.Empty(catalogue.GroundCandidates);
        Assert.Empty(catalogue.Spawns);
        Assert.Empty(catalogue.Zeppelins);
    }
}
