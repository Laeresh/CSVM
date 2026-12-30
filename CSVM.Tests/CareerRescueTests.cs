using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The rescue. The board converts a share of its offers on a stream of its own, so every other offer rolls as it did.
/// A wingman who bailed out falls behind the lines, his rescue posted on the moored board. The sortie is a raid on a pickup site
/// screened for its run. A won rescue brings the wingman back; one lost, given up or left to expire loses him.</summary>
public class CareerRescueTests
{
    // The --career-seed= whose first offer is a threat 1 C3 rescue (CareerSuites' RescueSeed).
    private const ulong RescueSeed = 42;

    // Every --career-seed= a suite, a menu aid or a unit test pins, whose first offer must keep its job.
    private static readonly ulong[] PinnedSeeds = { 0, 1, 3, 7, 8, 9, 10, 32, 1086, 46, 47, 50, 51, 63, 70, 108, 129, 136, 179, 360, 399, 598, 623, 656, 2963, 1707, 2198, 7711, 7717, 14136, 41414, 51234 };

    // The default tunes with every bailed-out wingman offered his rescue.
    private static CareerTunes Tunes => CareerTunes.Default with { Heat = CareerTunes.Default.Heat with { RivalTakeChancePerStrength = 1 }, Contracts = CareerTunes.Default.Contracts with { RescueOfferChance = 1 } };

    [Fact]
    public void TheBoard_ConvertsOnItsOwnStream_AndEveryOtherOfferRollsAsBefore()
    {
        var tunes = CareerTunes.Default with { Contracts = CareerTunes.Default.Contracts with { PirateEmployerChance = 0, AirRaceChance = 0, TrainDefenceChance = 0, TrainAttackChance = 0 } };
        var before = tunes with { Contracts = tunes.Contracts with { RescueChance = 0 } };
        int open = 0, rescues = 0;
        foreach (var port in CareerPorts.All)
        {
            for (ulong seed = 1; seed <= 40; seed++)
            {
                var (now, then) = (new ContractBoard(port), new ContractBoard(port));
                now.Refresh(seed * 7919, 1, tunes);
                then.Refresh(seed * 7919, 1, before);
                Assert.Equal(then.Offers.Select(o => o.Id), now.Offers.Select(o => o.Id));
                foreach (var (a, b) in then.Offers.Zip(now.Offers))
                {
                    if (b.Job != JobType.Rescue)
                    {
                        Assert.Equal(a, b);
                        continue;
                    }

                    Assert.True(CareerDice.For(seed * 7919, ContractBoard.RescueStream, a.Id).Unit(0) < tunes.Contracts.RescueChance);
                    Assert.Equal((a.Id, a.Employer, a.Threat, a.Seed, a.Chapter, a.Generated), (b.Id, b.Employer, b.Threat, b.Seed, b.Chapter, b.Generated));
                }

                open += now.Offers.Count(o => o.Job is not (JobType.Recon or JobType.Smuggling) && CareerSorties.CanFly(o.Chapter, JobType.Rescue));
                rescues += now.Offers.Count(o => o.Job == JobType.Rescue);
            }
        }

        Assert.InRange((double)rescues / open, tunes.Contracts.RescueChance - 0.03, tunes.Contracts.RescueChance + 0.03);
    }

    [Fact]
    public void EveryPinnedSeed_KeepsItsFirstOffersJob_AndTheRescueSeedFliesARescueOnHawaii()
    {
        Assert.All(PinnedSeeds, seed => Assert.True(CareerDice.For(seed, ContractBoard.RescueStream, 1).Unit(0) >= CareerTunes.Default.Contracts.RescueChance, $"seed {seed}"));
        var offer = ContractBoard.FirstOffer(RescueSeed);
        Assert.Equal((JobType.Rescue, "C3", 1), (offer.Job, offer.Chapter, offer.Threat));
        Assert.Equal(new MissionObjective(ObjectiveKind.PickUp, true), CareerBriefing.Primary(JobType.Rescue));
    }

    [Fact]
    public void ItsSpec_IsARaidOnOneSite_ReachedThenPickedUp()
    {
        var grid = Grid().WithPickups(Grid().GroundCandidates.Select((c, i) => new PickupSite(new Vector3(c.X, c.Altitude, c.Z), 15f * (i % 24))));
        Assert.Null(MissionGenerator.Generate(new Contract(1, JobType.Rescue, EmployerKind.Militia, 2, 1000, 0, 5, 1), Grid(), 1));
        for (ulong seed = 1; seed <= 50; seed++)
        {
            var spec = MissionGenerator.Generate(new Contract(1, JobType.Rescue, EmployerKind.Militia, 2, 1000, 0, 5, seed), grid, 1)!;
            Assert.Single(spec.Waypoints);
            Assert.Contains(spec.Pickup!.Value, grid.Pickups);
            Assert.Equal((spec.Pickup.Value.Position.X, spec.Pickup.Value.Position.Z), (spec.Waypoints[0].X, spec.Waypoints[0].Z));
            Assert.Equal(spec.Waypoints[0], spec.Centre);
            Assert.Equal(new[] { new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: 0), new MissionObjective(ObjectiveKind.PickUp, true) }, spec.Objectives);
            Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Initial);
            Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Reserve);
            Assert.Equal(ReserveTrigger.HalfFirstWaveDown, spec.ReserveTrigger);
        }
    }

    [Fact]
    public void ARun_LandsCentredOnTheSite_AndIsRefusedOffLevelClearLand()
    {
        var tunes = CareerTunes.Default;
        var site = new Vector3(1000f, 0f, 1000f);
        var flat = new Ground((_, _) => 50f);
        Assert.Equal(0f, Pickup.HeadingFor(site, flat, tunes));
        var path = Pickup.PathOver(site, 0f, flat, tunes)!;
        Assert.Equal(new[] { 50f + tunes.Sortie.RescueApproachHeight, 50f + tunes.Sortie.RescueFlareHeight, 50f, 50f, 50f }, path.Select(p => p.Y));
        Assert.Equal(new Vector2(site.X, site.Z), new Vector2((path[2].X + path[3].X) / 2f, (path[2].Z + path[3].Z) / 2f));
        Assert.Equal(tunes.Sortie.RescueRollout, path[2].DistanceTo(path[3]), 3);

        // A 5 m ridge ringing the site crosses every rollout; the sea, or a node beside the site, refuses it too.
        Assert.Null(Pickup.HeadingFor(site, new Ground((x, z) => MathF.Abs(new Vector2(x - site.X, z - site.Z).Length() - 10f) < 2f ? 55f : 50f), tunes));
        Assert.Null(Pickup.HeadingFor(site, new Ground((_, _) => 50f, water: true), tunes));
        Assert.Null(Pickup.HeadingFor(site, new Ground((_, _) => 50f, occupied: (x, z) => new Vector2(x - site.X, z - site.Z).Length() < 20f), tunes));
    }

    [Fact]
    public void ARidgeUnderTheApproach_RaisesItsStart_AndTheLowestApproachIsChosen()
    {
        var tunes = CareerTunes.Default;
        var site = new Vector3(1000f, 0f, 1000f);
        // A ridge 100 m high across heading 0's approach, which comes in from +z.
        var ridge = new Ground((_, z) => 50f + (100f * MathF.Exp(-MathF.Pow((z - site.Z - 320f) / 60f, 2f))));
        var path = Pickup.PathOver(site, 0f, ridge, tunes)!;
        Assert.True(path[0].Y > 50f + tunes.Sortie.RescueApproachHeight);
        AssertClears(path, ridge, tunes);
        float heading = Pickup.HeadingFor(site, ridge, tunes)!.Value;
        Assert.Equal(50f + tunes.Sortie.RescueApproachHeight, Pickup.PathOver(site, heading, ridge, tunes)![0].Y);
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void EveryBiomeWithPads_OffersAPickupWhoseRunFitsAndClearsItsGround()
    {
        var tunes = CareerTunes.Default;
        foreach (string biome in new[] { "appalachia", "desert", "islands", "plains" })
        {
            var tiles = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", biome + ".json")), BiomeProfile.Named(biome));
            var grid = GeneratedWorld.Solve(tiles, 1)!;
            var sites = GeneratedSites.From(grid);
            Assert.True(sites.Pickups.Count > 0, $"{biome} 1 offers no pickup site on its {sites.Pads.Count} pads");
            var ground = new GridGround(grid);
            foreach (var site in sites.Pickups)
            {
                Assert.Contains(sites.Pads, p => p.Position.X == site.Position.X && p.Position.Z == site.Position.Z);
                var path = Pickup.PathOver(site.Position, site.HeadingDeg, ground, tunes)!;
                Assert.True(Pickup.Fits(path, ground, tunes), $"{biome} pickup at ({site.Position.X:0},{site.Position.Z:0})");
                AssertClears(path, ground, tunes);
            }
        }
    }

    [Fact]
    public void TheMeasuredPickupFile_GivesAChaptersLandCandidatesTheirRuns()
    {
        var sites = CareerLandSites.Parse("{\"C3\":[[0,0],[800,0]]}", "{\"C3\":[[800,0,45]]}");
        var grid = sites.OnLand("C3", Grid());
        Assert.Equal(new[] { new PickupSite(new Vector3(800f, 400f, 0f), 45f) }, grid.Pickups);
        Assert.Empty(sites.OnLand("C5", Grid()).Pickups);
        Assert.Contains("[800,0,45]", CareerLandSites.WritePickups(new Dictionary<string, IEnumerable<(GroundCandidate, float)>> { ["C3"] = new[] { (grid.GroundCandidates[1], 45f) } }));
    }

    [Fact]
    public void AWingmanWhoBailedOut_IsDown_AndHisRescueWonBringsHimBack()
    {
        var (state, pilot) = Downed();
        Assert.True(pilot.Downed);
        Assert.False(pilot.IsFit);
        var rescue = state.Voyage.Board.Offers.Single(o => o.Downed == pilot.Id);
        Assert.Equal((JobType.Rescue, 0, ContractBoard.DownedIdBase - pilot.Id), (rescue.Job, rescue.Fee, rescue.Id));
        Assert.Equal(state.Tunes.Contracts.BoardSize, state.Voyage.Board.Offers.Count(o => o.Id > 0));

        Assert.NotNull(state.Jobs.Accept(rescue.Id));
        state.CompleteSortie(new SortieResult { PrimaryMet = true });
        Assert.Same(pilot, state.Hands.Member(pilot.Id));
        Assert.False(pilot.Downed);
        Assert.True(pilot.IsFit || pilot.Injury != InjuryState.None);
    }

    [Fact]
    public void ARescueLost_GivenUp_OrExpired_LosesTheWingman()
    {
        var (lost, a) = Downed();
        lost.Jobs.Accept(lost.Voyage.Board.Offers.Single(o => o.Downed == a.Id).Id);
        lost.CompleteSortie(new SortieResult { PrimaryMet = false });
        Assert.Null(lost.Hands.Member(a.Id));

        var (abandoned, b) = Downed();
        abandoned.Jobs.Accept(abandoned.Voyage.Board.Offers.Single(o => o.Downed == b.Id).Id);
        abandoned.Jobs.AbandonContract();
        Assert.Null(abandoned.Hands.Member(b.Id));

        var (expired, c) = Downed();
        int last = expired.Voyage.Board.Offers.Single(o => o.Downed == c.Id).ExpiresOn;
        while (expired.Day <= last)
        {
            Assert.NotNull(expired.Hands.Member(c.Id));
            expired.AdvanceDays(1);
        }

        Assert.Null(expired.Hands.Member(c.Id));
    }

    [Fact]
    public void TheDownedState_AndTheRescuesOwnPilot_SurviveASave()
    {
        var (state, pilot) = Downed();
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.True(loaded.Hands.Member(pilot.Id)!.Downed);
        Assert.Contains(loaded.Voyage.Board.Offers, o => o.Downed == pilot.Id && o.Job == JobType.Rescue && o.EmployerFaction == null);
    }

    [Fact]
    public void ARescueTakenButNotFlown_IsWithdrawnPastTheMaxDays_AndItsWingmanLeaves()
    {
        var (state, pilot) = Downed();
        var rescue = state.Jobs.Accept(state.Voyage.Board.Offers.Single(o => o.Downed == pilot.Id).Id)!;
        int last = rescue.OfferedOn + state.Tunes.Contracts.RescueMaxDays;
        Assert.True(last > rescue.ExpiresOn);
        while (state.Day <= last)
        {
            Assert.Equal(rescue.Id, state.Jobs.ActiveContract?.Id);
            Assert.NotNull(state.Hands.Member(pilot.Id));
            state.AdvanceDays(1);
        }

        Assert.Null(state.Jobs.ActiveContract);
        Assert.Null(state.Hands.Member(pilot.Id));
    }

    [Fact]
    public void TheMaxDays_WithdrawAnOfferStillOnTheBoard()
    {
        var (state, pilot) = Downed(Tunes with { Contracts = Tunes.Contracts with { RescueMaxDays = 1 } });
        var rescue = state.Voyage.Board.Offers.Single(o => o.Downed == pilot.Id);
        while (state.Day <= rescue.OfferedOn + 1)
        {
            state.AdvanceDays(1);
        }

        Assert.True(state.Day <= rescue.ExpiresOn);
        Assert.DoesNotContain(state.Voyage.Ports.SelectMany(p => p.Board.Offers), o => o.Downed != null);
        Assert.Null(state.Hands.Member(pilot.Id));
    }

    [Fact]
    public void TheDeadline_SurvivesASave_ReadOffTheRescuesOwnDay()
    {
        var (state, pilot) = Downed();
        var rescue = state.Jobs.Accept(state.Voyage.Board.Offers.Single(o => o.Downed == pilot.Id).Id)!;
        state.AdvanceDays(3);

        // A save of the landed rescue's shape: the deadline is its OfferedOn's, no key of its own.
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(rescue.OfferedOn, loaded.Jobs.ActiveContract!.OfferedOn);
        while (loaded.Day <= rescue.OfferedOn + loaded.Tunes.Contracts.RescueMaxDays)
        {
            Assert.NotNull(loaded.Hands.Member(pilot.Id));
            loaded.AdvanceDays(1);
        }

        Assert.Null(loaded.Hands.Member(pilot.Id));
        Assert.Null(loaded.Jobs.ActiveContract);
    }

    [Fact]
    public void AWingmanOfferedNoRescue_IsLost_AndNoOtherOfferMoves()
    {
        var (offered, a) = Downed();
        var (none, b) = Downed(Tunes with { Contracts = Tunes.Contracts with { RescueOfferChance = 0 } }, out var outcome);
        Assert.Equal(a.Id, b.Id);
        Assert.Equal(new[] { b.Id }, outcome.Lost);
        Assert.Empty(outcome.Downed);
        Assert.Null(none.Hands.Member(b.Id));
        Assert.Equal(offered.Voyage.Ports.SelectMany(p => p.Board.Offers).Where(o => o.Downed == null), none.Voyage.Ports.SelectMany(p => p.Board.Offers));
    }

    [Fact]
    public void TheRescueOffer_IsALowChance_OnItsOwnStream()
    {
        Assert.InRange(CareerTunes.Default.Contracts.RescueOfferChance, 0.01, 0.25);
        int offered = 0, rolls = 0;
        for (ulong seed = 1; seed <= 50; seed++)
        {
            for (int crew = 1; crew <= 40; crew++, rolls++)
            {
                double unit = CareerDice.For(seed, Jobs.RescueOfferStream, 3, crew).Unit(0);
                Assert.Equal(unit, CareerDice.For(seed, Jobs.RescueOfferStream, 3, crew).Unit(0));
                offered += unit < CareerTunes.Default.Contracts.RescueOfferChance ? 1 : 0;
            }
        }

        Assert.InRange((double)offered / rolls, CareerTunes.Default.Contracts.RescueOfferChance - 0.03, CareerTunes.Default.Contracts.RescueOfferChance + 0.03);
    }

    private static (CareerState State, CrewMember Pilot) Downed(CareerTunes? tunes = null) => Downed(tunes, out _);

    // A fresh gang whose first board contract over a world offering rescues a wingman bailed out of. Rivals take an offer each week.
    private static (CareerState State, CrewMember Pilot) Downed(CareerTunes? tunes, out SortieOutcome outcome)
    {
        var starters = new[] { 0, 1 }.Select(i => new CustomPlaneDef { Name = "Plane " + i, Airframe = 5, Engine = 1 });
        var state = CareerState.New("Rescue Gang", 7, starters, tunes ?? Tunes);
        var offer = state.Voyage.Board.Offers.First(o => o.Job is JobType.Patrol or JobType.Strike && CareerSorties.CanFly(o.Chapter, JobType.Rescue));
        state.Jobs.Accept(offer.Id);
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        outcome = state.CompleteSortie(new SortieResult { PrimaryMet = false, Planes = { new PlaneReport { Plane = 1, Pilot = pilot.Id, Crashed = true, Bailed = true, Injury = InjuryOutcome.Unhurt } } });
        return (state, pilot);
    }

    // The path's approach and flare never pass under the ground, sampled every metre.
    private static void AssertClears(Vector3[] path, IGroundProbe ground, CareerTunes tunes)
    {
        for (int leg = 0; leg < 2; leg++)
        {
            float length = new Vector2(path[leg + 1].X - path[leg].X, path[leg + 1].Z - path[leg].Z).Length();
            for (float d = 0f; d <= length; d += 1f)
            {
                var p = path[leg].Lerp(path[leg + 1], d / length);
                float under = ground.Sample(p.X, p.Z)!.Value.Height;
                Assert.True(p.Y >= under - 0.5f, $"leg {leg} at {d:0} m flies at {p.Y:0.0} m over ground at {under:0.0} m");
            }
        }
    }

    // Ten nets of ten points on an 800 m grid at 400 m altitude, as MissionGeneratorTests'.
    private static SiteCatalogue Grid() => SiteCatalogue.Build(Enumerable.Range(0, 10).Select(n => new AiNet
    {
        Id = n + 1,
        Name = $"Grid{n}",
        Nodes = Enumerable.Range(0, 10).Select(i => new AiNetNode(new Vector3(i * 800f, 400f, n * -800f), new float[0])).ToList(),
        Edges = Enumerable.Range(0, 9).Select(i => (i, i + 1)).ToList(),
    }), new SpawnPoint[0], new ZeppelinSite[0]);

    private sealed class Ground(Func<float, float, float> height, bool water = false, Func<float, float, bool>? occupied = null) : IGroundProbe
    {
        public GroundSample? Sample(float x, float z) => new GroundSample(height(x, z), water);

        public bool Occupied(float x, float z, float radius) => occupied?.Invoke(x, z) ?? false;
    }

    // A solved grid as GeneratedSites reads its ground.
    private sealed class GridGround(GeneratedWorld.Grid grid) : IGroundProbe
    {
        public GroundSample? Sample(float x, float z) => new GroundSample(grid.HeightAt(x, z), grid.WaterAt(x, z));

        public bool Occupied(float x, float z, float radius) =>
            grid.PavedNear(x, z, radius) || grid.Objects.Any(o => new Vector2(o.Position.X - x, o.Position.Z - z).Length() < radius + o.Radius);
    }
}
