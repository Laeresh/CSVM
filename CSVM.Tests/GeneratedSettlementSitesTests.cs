using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The Plains settlements as mission sites. Each town's elevator is a landmark with a circuit. Towns and pirate bases
/// are offered to strikes and ground defences, and a struck base's own models are its targets. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedSettlementSitesTests
{
    private static readonly SeamTiles Plains = SeamTiles.Parse(
        File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));

    private static readonly Contract Strike = new(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, 1);

    // Worlds solved once by biome, seed and pins, for this class's tests, which xunit runs one at a time.
    private static readonly Dictionary<(string?, int, string), (GeneratedWorld.Grid Grid, SiteCatalogue Sites)> Worlds = new();

    /// <summary>A Plains catalogue offers every town and pirate base the grid laid. It names each town's elevator as a landmark
    /// circled by a route of its own, which a patrol flies. The desert and the islands offer none and keep their landmarks.</summary>
    [Fact]
    public void PlainsOfferTownsBasesAndElevatorCircuits()
    {
        foreach (int seed in new[] { 1, 3 })
        {
            var (grid, sites) = World(Plains, seed);
            var laid = grid.Settlements.Where(s => s.Kind is GeneratedSettlements.Town or GeneratedSettlements.Base).ToList();
            Assert.Equal(laid.Select(s => (s.Kind, s.Centre.X, s.Centre.Y)), sites.Settlements.Where(s => s.Kind != GeneratedSettlements.Works && GeneratedSites.PieceOf(s.Kind) == null).Select(s => (s.Kind, s.Position.X, s.Position.Z)));
            Assert.Contains(sites.Settlements, s => s.Kind == GeneratedSettlements.Base);

            var elevators = sites.Landmarks.Where(l => l.Kind == GeneratedSites.ElevatorKind).ToList();
            Assert.Equal(laid.Count(s => s.Kind == GeneratedSettlements.Town), elevators.Count);
            Assert.Equal(elevators.Count, elevators.Select(e => e.Route).Distinct().Count());
            foreach (var e in elevators)
            {
                var route = Assert.Single(sites.Routes, r => r.Net == e.Route);
                Assert.Contains(grid.Objects, o => o.Name == GeneratedSites.ElevatorModel && o.Position == e.Position);
                int ring = route.Points.Count(p => MathF.Abs(new Vector2(p.X - e.Position.X, p.Z - e.Position.Z).Length() - GeneratedSites.ElevatorRing) < 1f);
                Assert.True(ring >= 8, $"seed {seed}: {ring} points on the ring round the elevator at {e.Position}");
                Assert.All(route.Points, p => Assert.True(p.Y >= grid.HeightAt(p.X, p.Z) + grid.Profile.LaneClearance - 0.01f, $"seed {seed}: {route.Net} under its clearance"));
            }

            var patrol = CareerSorties.Generate(Plains.Profile!.Chapter, Strike with { Job = JobType.Patrol }, sites, 1)!;
            Assert.Contains(patrol.Route, sites.Landmarks.Select(e => e.Route));
        }

        foreach (var tiles in new[] { TileSolverTests.Desert, TileSolverTests.Islands })
        {
            for (int seed = 1; seed <= 3; seed++)
            {
                var (grid, sites) = World(tiles, seed);
                Assert.All(sites.Settlements, s => Assert.NotNull(GeneratedSites.PieceOf(s.Kind)));
                Assert.Equal(grid.Landmarks.Select(l => l.Kind), sites.Landmarks.Select(l => l.Kind).Where(k => GeneratedSites.PieceOf(k) == null));
            }
        }
    }

    /// <summary>A road trestle is a landmark with a circuit, and its bays over the water a site a strike names. The river past it
    /// is a lane a patrol flies, over its banks. A river with no trestle has the lane alone, and a world with no river neither.</summary>
    [Fact]
    public void ATrestleIsStruckAndTheRiverPatrolled()
    {
        string?[] Kinds(int seed) => World(Plains, seed).Sites.Landmarks.Select(l => (string?)l.Kind).Where(k => k is GeneratedSites.TrestleKind or GeneratedSites.RiverKind).ToArray();
        Assert.Empty(Kinds(2));
        Assert.Equal(new[] { GeneratedSites.RiverKind }, Kinds(5));
        Assert.Equal(new[] { GeneratedSites.TrestleKind, GeneratedSites.RiverKind }, Kinds(1));

        var (grid, sites) = World(Plains, 1);
        var trestle = Assert.Single(grid.Trestles);
        var works = Assert.Single(sites.Settlements, s => s.Kind == GeneratedSettlements.Works);
        var struck = grid.Objects.Where(o => o.Kind == SeamTiles.TileObject.ModelKind && Site.InCamp(works, $"pm_{o.Name}_0", o.Position)).ToList();
        Assert.InRange(struck.Count, 3, 4);
        Assert.All(struck, o => Assert.Equal("trestle_bay", o.Name));
        Assert.All(struck, o => Assert.True(grid.Lines!.WaterAt(o.Position.X, o.Position.Z) != null, $"the bay at {o.Position} stands on the bank"));

        var lane = Assert.Single(sites.Routes, r => r.Net == "gen_river");
        Assert.True(lane.Length >= GeneratedSites.MinRouteMetres);
        Assert.Contains(lane.Points, p => new Vector2(p.X, p.Z).DistanceTo(trestle.Middle) < GeneratedSites.MaxLeg);
        Assert.All(lane.Points, p =>
        {
            Assert.True(grid.Lines!.NearestOn(grid.Lines.River!, p.X, p.Z) is { Distance: < 100f }, $"the river's lane leaves it at {p}");
            Assert.True(p.Y >= grid.HeightAt(p.X, p.Z) + grid.Profile.LaneClearance - 0.01f, $"the river's lane is under its clearance at {p}");
        });

        var seeds = Enumerable.Range(1, 60).Select(s => Strike with { Seed = (ulong)s }).ToList();
        var strike = seeds.Where(c => MissionGenerator.SettlementFor(c, sites) == works).Select(c => CareerSorties.Generate(Plains.Profile!.Chapter, c, sites, 1)!).First();
        Assert.All(strike.Targets, t => Assert.Equal(MissionGenerator.FlakPrefab, t.Prefab));
        var flown = seeds.Select(c => CareerSorties.Generate(Plains.Profile!.Chapter, c with { Job = JobType.Patrol }, sites, 1)!.Route).ToHashSet();
        Assert.Contains("gen_river", flown);
        Assert.Contains("gen_trestle", flown);
    }

    /// <summary>A strike draws a pirate base, a town or neither on its own stream, and a ground defence a town or neither.
    /// Every other job and every catalogue without settlements draws none. A contract that names none flies as without settlements.</summary>
    [Fact]
    public void SettlementsAreDrawnOnTheirOwnStream()
    {
        var (_, sites) = World(Plains, 3, GeneratedSites.PinsFor(Strike, Plains, false, 3));
        var none = sites.WithSettlements(Array.Empty<SettlementSite>());
        var seeds = Enumerable.Range(1, 120).Select(s => Strike with { Seed = (ulong)s }).ToList();
        var strikes = seeds.Select(c => MissionGenerator.SettlementFor(c, sites)?.Kind).ToList();
        Assert.Contains(GeneratedSettlements.Base, strikes);
        Assert.Contains(GeneratedSettlements.Town, strikes);
        Assert.Contains(null, strikes);
        var defences = seeds.Select(c => MissionGenerator.SettlementFor(c with { Job = JobType.GroundDefence }, sites)?.Kind).Distinct().ToList();
        Assert.Equal(new string?[] { null, GeneratedSettlements.Town }, defences.OrderBy(k => k));
        Assert.All(seeds, c => Assert.Null(MissionGenerator.SettlementFor(c with { Job = JobType.Patrol }, sites)));
        Assert.All(seeds, c => Assert.Null(MissionGenerator.SettlementFor(c, none)));

        foreach (var c in seeds.Where(c => MissionGenerator.SettlementFor(c, sites) == null).Take(5))
        {
            var with = CareerSorties.Generate(Plains.Profile!.Chapter, c, sites, 1)!;
            var without = CareerSorties.Generate(Plains.Profile.Chapter, c, none, 1)!;
            Assert.Null(with.Settlement);
            Assert.Equal(without.Targets, with.Targets);
            Assert.Equal(without.Enemies, with.Enemies);
        }
    }

    /// <summary>A strike on a pirate base places only its flak, round the base, and the base's own models are its targets.
    /// Every model within its radius is that base's, tents and crates among them. A strike on a town and a ground defence
    /// at one stand the sortie's buildings inside the town's square, the placer dropping none.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void BasesAndTownsHoldTheirSorties() => SortiesHold(3);

    /// <summary><see cref="BasesAndTownsHoldTheirSorties"/> on worlds 3 and 13. Release tier. World 3 alone flies two base
    /// and two town strikes and two town ground defences.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void BasesAndTownsHoldTheirSortiesOverManySeeds() => SortiesHold(3, 13);

    private static void SortiesHold(params int[] seeds)
    {
        foreach (int seed in seeds)
        {
            int camps = 0, towns = 0;
            foreach (var job in new[] { JobType.Strike, JobType.GroundDefence })
            {
                // Two of each kind per job, so a ground defence flies to a town though the strikes already have two.
                var held = new Dictionary<string, int>();
                foreach (var c in Enumerable.Range(1, 60).Select(s => Strike with { Job = job, Seed = (ulong)s }))
                {
                    if (held.GetValueOrDefault(GeneratedSettlements.Base) >= 2 && held.GetValueOrDefault(GeneratedSettlements.Town) >= 2)
                        break;
                    // A ground defence pins nothing, so its contracts share one world.
                    var (grid, sites) = World(Plains, seed, GeneratedSites.PinsFor(c, Plains, false, seed));
                    if (MissionGenerator.SettlementFor(c, sites) is not { Kind: not GeneratedSettlements.Works } site || held.GetValueOrDefault(site.Kind) >= 2)
                        continue;
                    held[site.Kind] = held.GetValueOrDefault(site.Kind) + 1;
                    var spec = CareerSorties.Generate(Plains.Profile!.Chapter, c, sites, 1)!;
                    Assert.Equal(site, spec.Settlement);
                    var dumps = spec.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
                    if (site.Kind == GeneratedSettlements.Base)
                    {
                        camps++;
                        Assert.Empty(dumps);
                        Assert.All(spec.Targets, t => Assert.InRange(new Vector2(t.X - site.Position.X, t.Z - site.Position.Z).Length(), 199f, 201f));
                        var own = grid.Settlements.Single(s => s.Kind == GeneratedSettlements.Base && s.Centre.X == site.Position.X && s.Centre.Y == site.Position.Z);
                        var models = grid.Objects.Where(o => o.Kind == SeamTiles.TileObject.ModelKind).ToList();
                        var adopted = models.Where(o => Site.InCamp(site, $"pm_{o.Name}_0", o.Position)).ToList();
                        Assert.Contains(adopted, o => o.Name.StartsWith("tent", StringComparison.Ordinal));
                        Assert.Contains(adopted, o => o.Name.StartsWith("crate", StringComparison.Ordinal));
                        Assert.All(adopted, o => Assert.True(own.Area.HasPoint(new Vector2(o.Position.X, o.Position.Z)), $"seed {seed}: {o.Name} at {o.Position} is not the base's"));
                        Assert.Equal(models.Count(o => own.Area.HasPoint(new Vector2(o.Position.X, o.Position.Z))), adopted.Count);
                        Assert.False(Site.InCamp(site, "crate", site.Position));
                        Assert.False(Site.InCamp(site, "pm_pole_lamp_0", site.Position));
                    }
                    else
                    {
                        towns++;
                        Assert.InRange(dumps.Count, 3, 4);
                        var placed = GroundPlacer.Place(spec, new Probe(grid));
                        Assert.True(placed.Dropped.Count == 0, $"seed {seed} {c.Job} {c.Seed}: {placed.Dropped.Count} dropped in the town");
                        Assert.All(placed.Placed.Where(p => p.Prefab != MissionGenerator.FlakPrefab), p =>
                            Assert.True(new Vector2(p.Position.X - site.Position.X, p.Position.Z - site.Position.Z).Length() <= site.Radius + 50f, $"seed {seed}: a building at {p.Position} out of the town"));
                    }
                }
            }
            Assert.True(camps > 0 && towns > 0, $"seed {seed}: {camps} base and {towns} town sorties");
        }
    }

    private static (GeneratedWorld.Grid Grid, SiteCatalogue Sites) World(SeamTiles tiles, int seed, IReadOnlyList<TileSolver.Pin>? pins = null)
    {
        var key = (tiles.Profile?.Biome, seed, string.Join(";", pins ?? Array.Empty<TileSolver.Pin>()));
        if (!Worlds.TryGetValue(key, out var world))
        {
            var grid = GeneratedWorld.Solve(tiles, seed, pins)!;
            Worlds[key] = world = (grid, GeneratedSites.From(grid));
        }
        return world;
    }

    // The grid as the placer reads the built world: its height, its sea quads as water, its paving and objects as occupied.
    private sealed class Probe : IGroundProbe
    {
        private readonly GeneratedWorld.Grid _grid;

        public Probe(GeneratedWorld.Grid grid) => _grid = grid;

        public GroundSample? Sample(float x, float z) => new GroundSample(_grid.HeightAt(x, z), _grid.WaterAt(x, z));

        public bool Occupied(float x, float z, float radius) =>
            _grid.PavedNear(x, z, radius) || _grid.Objects.Any(o => new Vector2(o.Position.X - x, o.Position.Z - z).Length() < radius + o.Radius);
    }
}
