using System.IO;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career on every world, engine-free. A world's sites come from its campaign and
/// Instant Action missions. Every world hosts a patrol. A world without a target model refuses a
/// strike rather than placing it badly.</summary>
public class CareerWorldsTests
{
    [Fact]
    public void APortsBoard_OffersOnlyJobsItsWorldCanFly()
    {
        foreach (var port in CareerPorts.All)
        {
            var board = new ContractBoard(port);
            var jobs = new System.Collections.Generic.HashSet<JobType>();
            for (int day = 1; day <= 200; day++)
            {
                // The board's own offers; a neighbour's (id below 0) fly Barstow's world, which CareerGeneratedWorldsTests covers.
                board.Refresh(11, day, CareerTunes.Default);
                jobs.UnionWith(board.Offers.Where(o => o.Id > 0).Select(o => o.Job));
                Assert.All(board.Offers.Where(o => o.Id > 0), o => Assert.Equal(port.World, o.Chapter));
            }

            bool thin = port.World is "C1B" or "C1C" or "C2B";
            // Thin worlds ship no target model, so no strike, ground defence, recon, smuggling run or rescue. Every world rolls every other job.
            // An air race only at an original world's port that ships a course, a train job only where the biome has a train world.
            var every = new[] { JobType.Patrol, JobType.Strike, JobType.Bounty, JobType.Duel, JobType.ClientDefence, JobType.ZeppelinAssault, JobType.CargoRaid, JobType.Escort, JobType.GroundDefence, JobType.Recon, JobType.Smuggling, JobType.AirRace, JobType.Rescue, JobType.TrainDefence, JobType.TrainAttack }
                .Where(j => j != JobType.AirRace || (port.Biome == null && CareerSorties.CanFly(port.World, JobType.AirRace)))
                .Where(j => j is not (JobType.TrainDefence or JobType.TrainAttack) || (port.Biome != null && TrainWorlds.WorldsOf(port.Biome).Count > 0));
            Assert.Equal((thin ? every.Where(j => j is not (JobType.Strike or JobType.GroundDefence or JobType.Recon or JobType.Smuggling or JobType.Rescue)) : every).ToArray(), jobs.Order().ToArray());
        }
    }

    [ExtractedDataTheory]
    [InlineData("C1")]
    [InlineData("C1B")]
    [InlineData("C1C")]
    [InlineData("C2")]
    [InlineData("C2B")]
    [InlineData("C3")]
    [InlineData("C4")]
    [InlineData("C5")]
    public void EachWorld_HostsWhatItsModelsCanPlace(string chapter)
    {
        var harvested = CareerSorties.HarvestSites(chapter, TestZrdr.Root, TestZrdr.Chapter(chapter), TestZrdr.Mission);
        var campaign = CampaignSequence.Load(TestZrdr.Root).Count(m => string.Equals(m.ChapterFolder, chapter, System.StringComparison.OrdinalIgnoreCase));
        // The Instant Action mission's start joins the campaign's.
        Assert.Equal(campaign + 1, harvested.Spawns.Count);

        var catalogue = CareerLandSites.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_land_sites.json")).OnLand(chapter, harvested);
        bool strikes = CareerSorties.ModelFor(chapter, "supply_dump") != null;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var patrol = new Contract(0, JobType.Patrol, EmployerKind.Broker, 3, 0, 0, 0, seed, chapter);
            Assert.NotNull(CareerSorties.Generate(chapter, patrol, catalogue, 1));
            Assert.NotNull(CareerSorties.Generate(chapter, patrol with { Job = JobType.Bounty }, catalogue, 1));
            Assert.NotNull(CareerSorties.Generate(chapter, patrol with { Job = JobType.Duel }, catalogue, 1));
            Assert.NotNull(CareerSorties.Generate(chapter, patrol with { Job = JobType.ClientDefence }, catalogue, 1)?.Client);
            Assert.NotNull(CareerSorties.Generate(chapter, patrol with { Job = JobType.ZeppelinAssault }, catalogue, 1)?.EnemyZeppelin);
            Assert.NotNull(CareerSorties.Generate(chapter, patrol with { Job = JobType.CargoRaid }, catalogue, 1)?.EnemyZeppelin);
            Assert.NotNull(CareerSorties.Generate(chapter, patrol with { Job = JobType.Escort }, catalogue, 1)?.Client);

            var strike = CareerSorties.Generate(chapter, patrol with { Job = JobType.Strike, Threat = 5 }, catalogue, 1);
            Assert.Equal(strikes, strike != null);
            Assert.Equal(strikes, CareerSorties.Generate(chapter, patrol with { Job = JobType.GroundDefence }, catalogue, 1)?.Targets.Count > 0);
            if (strike != null)
            {
                // A world with no gun of its own stands our battery (FlakBattery), so every strike buys flak.
                Assert.Contains(strike.Targets, t => t.Prefab == MissionGenerator.FlakPrefab);
            }
        }
    }
}
