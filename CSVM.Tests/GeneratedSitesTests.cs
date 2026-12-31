using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Vegetation;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's site catalogue over a generated world (<see cref="GeneratedSites"/>), on a
/// hand-made ground and on the shipped desert's solve. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedSitesTests
{

// An 8 km square, flat at 100 m west of x = 0 and a 30 degree ramp east of it. Rock lies north of z = 2000.
    private static readonly Rect2 Area = new(-4096f, -4096f, 8192f, 8192f);

    // Lanes on every 1 km line across the area, a point each 128 m, as tiles' pieces join on an open basin.
    private static readonly Vector2[][] Lanes = Enumerable.Range(0, 9).SelectMany(k => new[]
    {
        Enumerable.Range(0, 65).Select(i => new Vector2(-4096f + (i * 128f), -4096f + (k * 1024f))).ToArray(),
        Enumerable.Range(0, 65).Select(i => new Vector2(-4096f + (k * 1024f), -4096f + (i * 128f))).ToArray(),
    }).ToArray();

    // The borrowed chapter's zeppelin records as a harvest of C2 names them, the Pandora twice. Their poses lie far off
    // the world, so only the grid can place them.
    private static readonly ZeppelinSite[] Borrowed =
    {
        new(new Vector3(1e5f, 0f, 1e5f), 0f, "M2Pandora", SiteCatalogue.PandoraNode, "M02"),
        new(new Vector3(-1e5f, 0f, 1e5f), 0f, "M3Pandora", SiteCatalogue.PandoraNode, "M03"),
        new(new Vector3(1e5f, 0f, -1e5f), 0f, "M5Cargozep", "cargozep2", "M05", "enemy"),
        new(new Vector3(-1e5f, 0f, -1e5f), 0f, "IAZep", SiteCatalogue.ClientFallbackNode, CareerDirector.HostMission),
    };

    // The desert's lane clearance and borrowed chapter, the profile these tests' worlds are laid with.
    private static float LaneClearance => TileSolverTests.DesertProfile.LaneClearance;

    private static string Chapter => TileSolverTests.DesertProfile.Chapter;

    /// <summary>Candidates stand only on flat ground that is not rock, inside the area. Every route is a
    /// joined network of loops inside its window, each point clear of the ground under it.</summary>
    [Fact]
    public void CandidatesStandOnFlatGroundAndLanesStayInside()
    {
        var catalogue = GeneratedSites.Build(Lanes, new Ground(), Rock, Area, LaneClearance);

        Assert.NotEmpty(catalogue.GroundCandidates);
        Assert.All(catalogue.GroundCandidates, c =>
        {
            Assert.True(c.X < 0f && !Rock(c.X, c.Z), $"candidate on a slope or rock at ({c.X:0},{c.Z:0})");
            Assert.True(Area.HasPoint(new Vector2(c.X, c.Z)));
        });
        Assert.Equal(9, catalogue.Routes.Count);
        Assert.All(catalogue.Routes, r =>
        {
            AssertFlyable(r, (x, z) => new Ground().Sample(x, z)!.Value.Height);
            Assert.All(r.Points, p => Assert.True(Area.HasPoint(new Vector2(p.X, p.Z))));
            // Loops only: every point has two lanes on, so the walk never turns back.
            Assert.All(Enumerable.Range(0, r.Points.Count), i => Assert.True(r.Edges.Count(e => e.A == i || e.B == i) >= 2));
        });
        // Over the flat west the lanes fly the clearance over 100 m; up the ramp they climb with it.
        Assert.Contains(catalogue.Routes.SelectMany(r => r.Points), p => p.X < -400f && MathF.Abs(p.Y - 100f - LaneClearance) < 0.01f);
        Assert.Contains(catalogue.Routes.SelectMany(r => r.Points), p => p.X > 2000f && p.Y > 1200f);
        Assert.Empty(catalogue.Spawns);
        Assert.Null(catalogue.Mooring);
    }

    /// <summary>Over the borrowed chapter both jobs generate from these sites. A threat 2 or 3 strike's
    /// and ground defence's targets are flat candidates. Each buys flak, which a generated world stands as our own battery.</summary>
    [Fact]
    public void BothJobsGenerateOverTheSites()
    {
        var catalogue = GeneratedSites.Build(Lanes, new Ground(), Rock, Area, LaneClearance);
        for (ulong seed = 1; seed <= 5; seed++)
        {
            var patrol = CareerSorties.Generate(Chapter, new Contract(0, JobType.Patrol, EmployerKind.Broker, 3, 0, 0, 0, seed), catalogue, 1);
            Assert.NotNull(patrol);
            // A generated world's patrol flies a loop of its own, joined to the lanes (MissionGenerator.WithLoop).
            Assert.Contains(catalogue.Routes.Append(patrol!.Loop).OfType<RouteSite>(), r => r.Net == patrol.Route);

            foreach (var (job, threat) in new[] { (JobType.Strike, 2), (JobType.Strike, 3), (JobType.GroundDefence, 2), (JobType.GroundDefence, 3) })
            {
                var sortie = CareerSorties.Generate(Chapter, new Contract(0, job, EmployerKind.Broker, threat, 0, 0, 0, seed), catalogue, 1);
                Assert.NotNull(sortie);
                Assert.NotEmpty(sortie!.Targets);
                Assert.Contains(sortie.Targets, t => t.Prefab == MissionGenerator.FlakPrefab);
                Assert.All(sortie.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab), t => Assert.Contains(catalogue.GroundCandidates, c => c.X == t.X && c.Z == t.Z));
                Assert.Null(sortie.Zeppelin);
            }
        }
    }

    /// <summary>G18: with valley lanes the routes are those lanes, unmoved, at the valley clearance over their own ground. A
    /// waypoint leg must keep near them. The hulls still fly the tile lanes, placed as without valleys.</summary>
    [Fact]
    public void ValleyLanesAreTheRoutesAndHoldTheLegs()
    {
        // Two valleys along x over the flat west, 2 km apart, joined at their 17th points by a link along z at x = -2300.
        Vector2[] Line(Vector2 a, Vector2 b) => Enumerable.Range(0, 33).Select(i => a.Lerp(b, i / 32f)).ToArray();
        var valleys = new[]
        {
            Line(new Vector2(-4000f, -1000f), new Vector2(-600f, -1000f)),
            Line(new Vector2(-4000f, 1000f), new Vector2(-600f, 1000f)),
            Line(new Vector2(-2300f, -1000f), new Vector2(-2300f, 1000f)),
        };
        var plain = GeneratedSites.Build(Lanes, new Ground(), Rock, Area, LaneClearance, hulls: Borrowed);
        var valley = GeneratedSites.Build(Lanes, new Ground(), Rock, Area, LaneClearance, hulls: Borrowed, valleys: valleys, valleyClearance: 120f);

        Assert.NotEmpty(valley.Routes);
        Assert.All(valley.Routes, r => Assert.StartsWith("gen_valley_", r.Net, StringComparison.Ordinal));
        Assert.All(valley.Routes.SelectMany(r => r.Points), p => Assert.True(p.Y > 219.99f && p.Y < 220.01f + GeneratedSites.EndLift && (MathF.Abs(MathF.Abs(p.Z) - 1000f) < 0.01f || MathF.Abs(p.X + 2300f) < 0.01f), $"{p} off its valley"));
        Assert.Contains(valley.Routes.SelectMany(r => r.Points), p => MathF.Abs(p.Y - 220f - GeneratedSites.EndLift) < 0.01f);
        Assert.NotEmpty(plain.Zeppelins);
        Assert.Equal(plain.Zeppelins.SelectMany(z => z.Route!.Points.Prepend(z.Position)), valley.Zeppelins.SelectMany(z => z.Route!.Points.Prepend(z.Position)));
        Assert.Null(plain.LegReach);
        Assert.True(plain.Follows(new Vector3(-3500f, 0f, -1000f), new Vector3(-1000f, 0f, 1000f)));
        Assert.True(valley.Follows(new Vector3(-3500f, 0f, -1000f), new Vector3(-1000f, 0f, -1000f)), "a leg down a valley");
        Assert.True(valley.Follows(new Vector3(-2300f, 0f, -1000f), new Vector3(-2300f, 0f, 1000f)), "a leg along the link");
        Assert.False(valley.Follows(new Vector3(-3500f, 0f, -1000f), new Vector3(-1000f, 0f, 1000f)), "a leg across the ridge between");
    }

    /// <summary>The desert's catalogue lies in the solved middle, inside the repeated border, and
    /// flies over its highest ground. The grid's height read matches the built chunk vertices.</summary>
    [Fact]
    public void TheDesertsSitesLieInsideItsMiddle()
    {
        var grid = GeneratedWorld.Solve(TileSolverTests.Desert, 1)!;
        var catalogue = GeneratedSites.From(grid);
        float inner = grid.HalfExtent - grid.BorderMetres;
        bool Inside(float x, float z) => MathF.Abs(x - GeneratedWorld.Centre.X) <= inner && MathF.Abs(z - GeneratedWorld.Centre.Y) <= inner;

        Assert.True(catalogue.Routes.Count >= 15, $"only {catalogue.Routes.Count} routes");
        Assert.True(catalogue.GroundCandidates.Count > 36, $"only {catalogue.GroundCandidates.Count} flat candidates");
        Assert.All(catalogue.GroundCandidates, c => Assert.True(Inside(c.X, c.Z) && !grid.RockAt(c.X, c.Z)));
        Assert.All(catalogue.Routes.SelectMany(r => r.Points), p => Assert.True(Inside(p.X, p.Z)));
        Assert.All(catalogue.Routes, r => AssertFlyable(r, grid.HeightAt));
        // The tiles' paths run on the half-cell lattice (edges' middles to the cell's middle); the wander bends most points off it.
        var points = catalogue.Routes.SelectMany(r => r.Points).ToList();
        float half = GeneratedWorld.ChunkMetres / 2f, low = GeneratedWorld.Centre.X - grid.HalfExtent;
        bool OffLattice(float v) => MathF.Abs(MathF.IEEERemainder(v - low, half)) > 40f;
        Assert.True(points.Count(p => OffLattice(p.X) && OffLattice(p.Z)) > points.Count / 2, $"{points.Count(p => OffLattice(p.X) && OffLattice(p.Z))} of {points.Count} off the lattice");
        Assert.Empty(grid.Pinned);

        var gz = World(out var world);
        GeneratedWorld.Apply(gz, 1, TileSolverTests.Desert);
        var chunk = gz.Meshes[gz.Nodes[world.PartitionCellNodes![100][0]].MeshIndex];
        Assert.All(chunk.Vertices, v => Assert.Equal(v.Y, grid.HeightAt(v.X, v.Z), 2));
    }

    /// <summary>A patrol's first wave spawns on a route's leading points in order. On the desert every route's
    /// first <see cref="GeneratedSites.Wave"/> points run along one lane, each a neighbour of the one before.</summary>
    [Fact]
    public void TheDesertsRoutesLeadAlongOneLane()
    {
        var catalogue = GeneratedSites.From(GeneratedWorld.Solve(TileSolverTests.Desert, 1)!);
        Assert.All(catalogue.Routes, r =>
        {
            for (int k = 1; k < GeneratedSites.Wave; k++)
            {
                Assert.Contains(r.Edges, e => (e.A, e.B) == (k - 1, k) || (e.A, e.B) == (k, k - 1));
            }
        });
    }

    /// <summary>A port sits where its seam name puts it, so two tiles meeting on an edge agree. On the solved desert
    /// every port inside the grid joins the pieces of both tiles it lies between.</summary>
    [Fact]
    public void PathPortsAgreeAcrossSeamsAndJoin()
    {
        var tiles = TileSolverTests.Desert;
        float cell = tiles.CellMetres;
        var ports = new Dictionary<string, HashSet<float>>();
        foreach (var t in tiles.Tiles)
        {
            int k = 0;
            foreach (var (cx, cz) in t.Cells)
            {
                for (int side = 0; side < 4; side++)
                {
                    var (dx, dz) = SeamTiles.Step(side);
                    if (t.Cells.Contains((cx + dx, cz + dz)))
                    {
                        continue;
                    }
                    string seam = t.Edges[k++];
                    // Edge side's walk position of a point on it, else NaN.
                    float Along(float x, float z) => side switch
                    {
                        0 when MathF.Abs(x - ((cx + 1) * cell)) < 0.01f => (z / cell) - cz,
                        1 when MathF.Abs(z - ((cz + 1) * cell)) < 0.01f => cx + 1 - (x / cell),
                        2 when MathF.Abs(x - (cx * cell)) < 0.01f => cz + 1 - (z / cell),
                        3 when MathF.Abs(z - (cz * cell)) < 0.01f => (x / cell) - cx,
                        _ => float.NaN,
                    };
                    var here = t.Paths.Select(l => Along(l[0].X, l[0].Z)).Where(s => s >= 0f && s <= 1f).Select(s => MathF.Round(s, 3));
                    if (!ports.TryGetValue(seam, out var set))
                    {
                        ports[seam] = set = new HashSet<float>();
                    }
                    set.UnionWith(here.DefaultIfEmpty(-1f));
                }
            }
        }

        Assert.All(ports, p =>
        {
            Assert.True(p.Value.Count == 1, $"{p.Key} has ports at {string.Join(", ", p.Value)}");
            float s = p.Value.Single(), back = ports[SeamTiles.Reverse(p.Key)].Single();
            Assert.True(s < 0f ? back < 0f : MathF.Abs(s + back - 1f) < 0.002f, $"{p.Key} at {s}, {SeamTiles.Reverse(p.Key)} at {back}");
            Assert.Equal(p.Key.StartsWith("HH", StringComparison.Ordinal), s < 0f);
        });

        foreach (bool coast in new[] { false, true })
        {
            var grid = GeneratedWorld.Solve(tiles, 3, null, coast)!;
            var (at, links) = GeneratedSites.Join(grid.Paths);
            float low = GeneratedWorld.Centre.X - grid.HalfExtent, high = GeneratedWorld.Centre.X + grid.HalfExtent;
            bool OnInnerEdge(Vector2 p) => p.X > low + 1f && p.X < high - 1f && p.Y > low + 1f && p.Y < high - 1f
                && (MathF.Abs(MathF.IEEERemainder(p.X - low, cell)) < 0.01f || MathF.Abs(MathF.IEEERemainder(p.Y - low, cell)) < 0.01f);
            // Each tile's piece starts at its port, so a port inside the grid starts a piece from each side, joined on one point.
            var ends = grid.Paths.Select(l => l[0]).Where(OnInnerEdge).ToList();
            Assert.True(ends.Count > 100, $"only {ends.Count} ports");
            Assert.All(ends, p => Assert.True(ends.Count(q => q.DistanceTo(p) < 0.5f) == 2, $"port at {p} starts {ends.Count(q => q.DistanceTo(p) < 0.5f)} pieces"));
            Assert.All(ends, p => Assert.Equal(1, at.Count(q => q.DistanceTo(p) < 0.5f)));
        }
    }

    /// <summary>On a coastal desert no ground candidate stands on the sea, and a strike's base stands landward of
    /// the coast cells. The stage spec carries the coast.</summary>
    [Fact]
    public void ACoastalDesertKeepsItsSitesOnLand()
    {
        var tiles = TileSolverTests.Desert;
        var grid = GeneratedWorld.Solve(tiles, 3, null, coast: true)!;
        var catalogue = GeneratedSites.From(grid);
        Assert.True(grid.WaterQuads > 0);
        Assert.True(catalogue.GroundCandidates.Count > 10, $"only {catalogue.GroundCandidates.Count} candidates");
        Assert.All(catalogue.GroundCandidates, c => Assert.False(grid.WaterAt(c.X, c.Z), $"a candidate on the sea at ({c.X}, {c.Z})"));

        float landward = GeneratedWorld.Centre.Y - grid.HalfExtent + ((GeneratedWorld.BorderCells(grid.Profile) + grid.Profile.Sea.CoastCells) * GeneratedWorld.ChunkMetres);
        for (ulong seed = 1; seed <= 5; seed++)
        {
            var contract = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, seed);
            var site = Assert.Single(GeneratedWorld.Solve(tiles, 3, GeneratedSites.PinsFor(contract, tiles, coast: true), coast: true)!.Pinned);
            Assert.True(site.Position.Y >= landward, $"base at {site}");
        }

        var spec = Spec.SessionSpec.Parse(new[] { "--stage=generated:desert-coast,3" });
        Assert.Equal((3, true), (spec.World.GeneratedSeed, spec.World.GeneratedCoast));
        Assert.False(Spec.SessionSpec.Parse(new[] { "--stage=generated:desert,3" }).World.GeneratedCoast);
    }

    /// <summary>On the desert and the coast the borrowed records become the mooring, cargo, client and assault hulls, one per
    /// hull node. Each starts on a level lane route of loops alone. Every start clears the ground within
    /// <see cref="GeneratedSites.MooringLook"/>, and the starts stand apart. The career's height rule raises a flown route in the
    /// built world. All four zeppelin jobs generate over it. The records' own poses and names move nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheZeppelinJobsFlyOverTheGrid(bool coast)
    {
        var grid = GeneratedWorld.Solve(TileSolverTests.Desert, 1, null, coast)!;
        var catalogue = GeneratedSites.From(grid, hulls: Borrowed);
        float inner = grid.HalfExtent - grid.BorderMetres;
        bool Inside(Vector3 p) => MathF.Abs(p.X - GeneratedWorld.Centre.X) <= inner && MathF.Abs(p.Z - GeneratedWorld.Centre.Y) <= inner;

        Assert.Equal(3, catalogue.Zeppelins.Count);
        Assert.Equal((SiteCatalogue.PandoraNode, "M02"), (catalogue.Mooring?.Node, catalogue.Mooring?.Mission));
        Assert.Equal(("cargozep2", "M05"), (catalogue.Cargo?.Node, catalogue.Cargo?.Mission));
        Assert.Equal(SiteCatalogue.ClientFallbackNode, catalogue.Client?.Node);
        Assert.Equal(SiteCatalogue.ClientFallbackNode, catalogue.Assault?.Node);
        Assert.All(catalogue.Zeppelins, z =>
        {
            var route = z.Route!;
            Assert.Equal(z.Net, route.Net);
            Assert.DoesNotContain(catalogue.Routes, r => r.Net == z.Net);
            Assert.Contains(z.Position, route.Points);
            AssertClear(grid, z.Position, GeneratedSites.MooringLook, $"{z.Node}'s start");
            Assert.All(route.Points, p =>
            {
                Assert.True(Inside(p), $"{z.Net} at {p}");
                Assert.Equal(z.Position.Y, p.Y);
            });
            // Loops only: a dead end would turn a flying hull about, off the lane.
            Assert.All(Enumerable.Range(0, route.Points.Count), i => Assert.True(route.Edges.Count(e => e.A == i || e.B == i) >= 2));
        });
        Assert.All(catalogue.Zeppelins, a => Assert.All(catalogue.Zeppelins.Where(b => b != a), b =>
            Assert.True(new Vector2(a.Position.X - b.Position.X, a.Position.Z - b.Position.Z).Length() >= GeneratedSites.HullSpacing, $"{a.Node} beside {b.Node}")));

        foreach (var job in new[] { JobType.CargoRaid, JobType.Escort, JobType.ClientDefence, JobType.ZeppelinAssault })
        {
            var mission = CareerSorties.Generate(Chapter, new Contract(0, job, EmployerKind.Broker, 3, 0, 0, 0, 5), catalogue, 1);
            Assert.True((mission?.EnemyZeppelin ?? mission?.Client)?.Route != null, $"{job} flies no generated hull");
        }

        // The grid alone places them: a later biome's own records, under other names and poses, start and fly the same.
        var other = GeneratedSites.From(grid, hulls: new[] { "a", "b", "a", "c" }.Select(n => new ZeppelinSite(Vector3.One, 90f, "x", n, "M01")));
        Assert.Equal(catalogue.Zeppelins.Select(z => (z.Position, z.YawDeg, z.Net)), other.Zeppelins.Select(z => (z.Position, z.YawDeg, z.Net)));
        // The hulls change no patrol route.
        Assert.Equal(GeneratedSites.From(grid).Routes.Select(r => r.Net), catalogue.Routes.Select(r => r.Net));
    }

    /// <summary>G65: a hull's route never flies under its record's own height. C2's cargozep2 keeps its 475 m where the lane
    /// clearance alone sat lower. A record under the lane level changes nothing.</summary>
    [Fact]
    public void AHullFliesNoLowerThanItsRecord()
    {
        var grid = GeneratedWorld.Solve(TileSolverTests.Desert, 1)!;
        var low = GeneratedSites.From(grid, hulls: Borrowed);
        var high = GeneratedSites.From(grid, hulls: Borrowed.Select(z => z with { Position = z.Position with { Y = 475f } }));
        Assert.All(low.Zeppelins, z => Assert.True(z.Position.Y < 475f, $"{z.Node} already at {z.Position.Y:0} m, so the record height is untested"));
        Assert.All(high.Zeppelins, z =>
        {
            Assert.Equal(475f, z.Position.Y);
            Assert.All(z.Route!.Points, p => Assert.Equal(475f, p.Y));
        });
        Assert.Equal(low.Zeppelins.Select(z => (z.Position with { Y = 0f }, z.Net)), high.Zeppelins.Select(z => (z.Position with { Y = 0f }, z.Net)));
    }

    /// <summary>A generated site's route moves the record onto it, so the hull flies it rather than its chapter net.
    /// A chapter's site keeps the record as it is.</summary>
    [Fact]
    public void AGeneratedHullFliesItsOwnRoute()
    {
        var def = new ZeppelinDef
        {
            Node = "cargozep2",
            Position = new Vector3(1f, 2f, 3f),
            YawDeg = 5f,
            Net = "M5Cargozep",
            Targets = Array.Empty<string>(),
            Healthy = Array.Empty<ZeppelinHealthyZone>(),
            NumHealthyRequired = 1,
            Engines = Array.Empty<string>(),
            Gasbags = Array.Empty<ZeppelinGasbag>(),
            LeftCannons = Array.Empty<ZeppelinCannon>(),
            RightCannons = Array.Empty<ZeppelinCannon>(),
            CannonHealth = Array.Empty<ZeppelinCannonHealth>(),
        };
        var points = new[] { new Vector3(0f, 500f, 0f), new Vector3(600f, 500f, 0f), new Vector3(0f, 500f, 600f) };
        var route = new RouteSite("gen_zep_1_1", 7, points, new[] { (0, 1), (1, 2), (2, 0) }, 2048f);
        var site = new ZeppelinSite(points[0], 90f, route.Net, def.Node, "M05", "enemy", route);

        var flown = CareerDirector.Placed(def, 2, null, site);
        Assert.Equal((points[0], 90f, route.Net), (flown.Def.Position, flown.Def.YawDeg, flown.Def.Net));
        Assert.Equal(route.Net, flown.Route?.Name);
        Assert.Equal(points, flown.Route!.Nodes.Select(n => n.Position));
        var chapter = CareerDirector.Placed(def, 2, null, site with { Route = null });
        Assert.Equal(def, chapter.Def);
        Assert.Equal(CareerTunes.Default.Sortie.HullTurnRate, CareerDirector.Placed(def with { MaxRateYawDeg = 15f }, 2, null, null).Def.MaxRateYawDeg);
        Assert.Null(chapter.Route);
    }

    /// <summary>A strike pins the airfield inside the repeated border, and its targets stand on its level pad,
    /// off the paving and the buildings. Its paving is level within 0.5 m. The world build, solving with the same
    /// pins, lays the ground the catalogue read. A patrol pins nothing. Every zeppelin's start and route stand at
    /// least <see cref="GeneratedSites.HullLook"/> off the base, and the mooring is still there.</summary>
    [Fact]
    public void AStrikeFliesOverItsPinnedBase()
    {
        var tiles = TileSolverTests.Desert;
        Assert.Empty(GeneratedSites.PinsFor(new Contract(0, JobType.Patrol, EmployerKind.Broker, 3, 0, 0, 0, 7), tiles));
        for (ulong seed = 1; seed <= 5; seed++)
        {
            var contract = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, seed);
            var pins = GeneratedSites.PinsFor(contract, tiles);
            Assert.Equal(pins, GeneratedSites.PinsFor(contract, tiles));
            var grid = GeneratedWorld.Solve(tiles, 1, pins)!;
            var site = Assert.Single(grid.Pinned);
            Assert.Equal(GeneratedSites.BaseTile, tiles.Tiles[Assert.Single(pins).Tile].Name);
            Assert.Equal(3f * 2f * GeneratedWorld.ChunkMetres * GeneratedWorld.ChunkMetres, site.Area);
            float inner = grid.HalfExtent - grid.BorderMetres;
            Assert.True(MathF.Abs(site.Position.X - GeneratedWorld.Centre.X) <= inner && MathF.Abs(site.End.X - GeneratedWorld.Centre.X) <= inner
                && MathF.Abs(site.Position.Y - GeneratedWorld.Centre.Y) <= inner && MathF.Abs(site.End.Y - GeneratedWorld.Centre.Y) <= inner, $"base at {site}");

            var catalogue = GeneratedSites.From(grid, hulls: Borrowed);
            Assert.True(catalogue.GroundCandidates.Count >= 4, $"only {catalogue.GroundCandidates.Count} candidates on the base");
            Assert.NotNull(catalogue.Mooring);
            Assert.All(catalogue.Zeppelins.SelectMany(z => z.Route!.Points.Append(z.Position)), p =>
            {
                var near = new Vector2(Math.Clamp(p.X, site.Position.X, site.End.X), Math.Clamp(p.Z, site.Position.Y, site.End.Y));
                Assert.True(near.DistanceTo(new Vector2(p.X, p.Z)) >= GeneratedSites.HullLook, $"seed {seed}: a hull at {p} by the base {site}");
            });
            Assert.All(catalogue.GroundCandidates, c =>
                Assert.True(new Vector2(c.X, c.Z).DistanceTo(site.GetCenter()) <= GeneratedSites.BaseRadius && !grid.RockAt(c.X, c.Z)));
            // The base's buildings stand on the pad, and no candidate's footprint reaches the ground one covers.
            Assert.Contains(grid.Objects, o => site.HasPoint(new Vector2(o.Position.X, o.Position.Z)));
            Assert.All(catalogue.GroundCandidates, c => Assert.All(grid.Objects, o =>
                Assert.True(new Vector2(c.X - o.Position.X, c.Z - o.Position.Z).Length() >= o.Radius + 19f, $"candidate ({c.X:0},{c.Z:0}) on {o.Name}")));
            var strike = CareerSorties.Generate(Chapter, contract, catalogue, 1);
            Assert.NotNull(strike);
            // C15: its buildings stand on the pads it asks for, the airfield offered among them as a large one.
            Assert.Contains(catalogue.Pads, p => p.Size == GeneratedWorld.PadSize.Large && new Vector2(p.Position.X, p.Position.Z) == site.GetCenter());
            Assert.All(strike!.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab), t =>
                Assert.Contains(catalogue.Pads, p => new Vector2(t.X - p.Position.X, t.Z - p.Position.Z).Length() <= p.Radius));
            // The pad is level: the tile writes it flat and the swell holds still over it.
            var heights = catalogue.GroundCandidates.Select(c => grid.HeightAt(c.X, c.Z)).ToList();
            Assert.True(heights.Max() - heights.Min() < 0.5f, $"base heights {heights.Min():0.0}..{heights.Max():0.0}");
            Assert.All(catalogue.GroundCandidates, c => Assert.False(grid.PavedNear(c.X, c.Z, 19f), $"candidate ({c.X:0},{c.Z:0}) on the paving"));

            // The runway, taxiway and apron: every paved quad's corners at one height, all inside the pinned box.
            var paved = new List<float>();
            float m = GeneratedWorld.MeshMetres, x0 = GeneratedWorld.Centre.X - grid.HalfExtent, z0 = GeneratedWorld.Centre.Y - grid.HalfExtent;
            for (int qz = 0; qz < grid.Quads; qz++)
            {
                for (int qx = 0; qx < grid.Quads; qx++)
                {
                    if (grid.GroundAt(qx, qz) == GeneratedWorld.Ground.Paved)
                    {
                        Assert.True(site.HasPoint(new Vector2(x0 + ((qx + 0.5f) * m), z0 + ((qz + 0.5f) * m))));
                        paved.AddRange(new[] { (0, 0), (1, 0), (0, 1), (1, 1) }.Select(c => grid.HeightAt(x0 + ((qx + (0.001f + (0.998f * c.Item1))) * m), z0 + ((qz + (0.001f + (0.998f * c.Item2))) * m))));
                    }
                }
            }
            Assert.True(paved.Count >= 4 * 20, $"{paved.Count / 4} paved quads");
            Assert.True(paved.Max() - paved.Min() < 0.5f, $"paving heights {paved.Min():0.00}..{paved.Max():0.00}");
            // The apron runs under the hangars, the buildings and their lamps; the towers, masts and the depot stand off it.
            Assert.All(grid.Objects.Where(o => site.HasPoint(new Vector2(o.Position.X, o.Position.Z))), o =>
                Assert.True(OnApron(o.Name) == grid.PavedNear(o.Position.X, o.Position.Z, 1f), $"{o.Name} {(OnApron(o.Name) ? "off" : "on")} the paving"));

            if (seed == 1)
            {
                var gz = World(out var world);
                GeneratedWorld.Apply(gz, 1, tiles, pins);
                Assert.All(world.PartitionCellNodes!, cell =>
                    Assert.All(gz.Meshes[gz.Nodes[cell[0]].MeshIndex].Vertices, v => Assert.Equal(v.Y, grid.HeightAt(v.X, v.Z), 2)));

                // The vegetation keeps off the airfield's clearing: each base point within its reach of paving is kept clear.
                // The grid's own quad test judges the paving, not the outlines.
                Assert.NotEmpty(gz.Generated()!.PavedOutlines());
                var floors = HangarFootprints.Of(gz, clearance: HangarFootprints.DefaultClearanceM);
                for (float x = site.Position.X; x <= site.End.X; x += 8f)
                {
                    for (float z = site.Position.Y; z <= site.End.Y; z += 8f)
                    {
                        Assert.True(!grid.PavedNear(x, z, GeneratedWorld.AirfieldClearM) || floors.Covers(x, z), $"({x:0},{z:0}) by the paving not kept clear");
                    }
                }
            }
        }
    }

    /// <summary>A struck airfield keeps <see cref="GeneratedWorld.AirfieldClearM"/> of open ground round its paving in every
    /// biome, over several seeds. The Rich vegetation's footprint covers it, and no forest or planted tree stands in it.
    /// Its control tower stands clear of every path flown or taxied there.</summary>
    [Theory]
    [InlineData("desert")]
    [InlineData("islands")]
    [InlineData("plains")]
    [InlineData("appalachia")]
    public void AnAirfieldKeepsItsGroundClear(string biome)
    {
        var tiles = SeamTiles.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(BiomeProfile.Folder, $"{biome}.json")), BiomeProfile.Named(biome));
        for (int seed = 1; seed <= 3; seed++)
        {
            var contract = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, (ulong)seed);
            var grid = GeneratedWorld.Solve(tiles, seed, GeneratedSites.PinsFor(contract, tiles, world: seed))!;
            var site = Assert.Single(grid.Pinned);
            var clearing = new HangarFootprints(Array.Empty<Vector2[]>(), grid.AirfieldClearing());
            var forest = ForestCover.Of(grid);
            int ring = 0;
            for (float x = site.Position.X; x <= site.End.X; x += 32f)
            {
                for (float z = site.Position.Y; z <= site.End.Y; z += 32f)
                {
                    if (!grid.PavedNear(x, z, GeneratedWorld.AirfieldClearM))
                        continue;
                    ring++;
                    Assert.True(clearing.Covers(x, z), $"{biome} {seed}: ({x:0},{z:0}) by the paving not cleared");
                    Assert.False(forest?.DensityAt(x, z) > 0f, $"{biome} {seed}: forest at ({x:0},{z:0}) by the paving");
                }
            }
            Assert.True(ring > 500, $"{biome} {seed}: only {ring} points by the paving");
            Assert.All(GeneratedTrees.Place(grid), t =>
                Assert.False(grid.PavedNear(t.At.X, t.At.Z, GeneratedWorld.AirfieldClearM), $"{biome} {seed}: a tree at {t.At} by the paving"));
            Assert.All(grid.Objects.Where(o => OnApron(o.Name) && site.HasPoint(new Vector2(o.Position.X, o.Position.Z))), o =>
                Assert.True(grid.PavedNear(o.Position.X, o.Position.Z, 0f), $"{biome} {seed}: {o.Name} off the apron"));
            TowerKeepsClear(grid, site, $"{biome} {seed}");
        }
    }

    /// <summary>A struck airfield's runway stands edge lights 64 m apart down both its sides, none at the taxiway's mouth and
    /// none on the apron. A seed of each turn's axis.</summary>
    [Fact]
    public void ARunwayStandsEdgeLights()
    {
        var tiles = SeamTiles.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(BiomeProfile.Folder, "desert.json")), BiomeProfile.Named("desert"));
        // tile_core.py's AIRFIELD_PAVED runway: quads 14 to 34 along its x.
        const int runway = 34 - 14;
        Contract Strike(int seed) => new(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, (ulong)seed);
        // The first seed whose airfield's runway runs along x, and the first along z.
        var seeds = Enumerable.Range(1, 40).GroupBy(s => GeneratedSites.PinsFor(Strike(s), tiles, world: s)[0].Rotation % 2).Select(t => t.First()).ToList();
        Assert.Equal(2, seeds.Count);
        foreach (int seed in seeds)
        {
            var pins = GeneratedSites.PinsFor(Strike(seed), tiles, world: seed);
            var g = GeneratedWorld.Solve(tiles, seed, pins)!;
            var lights = GeneratedSettlements.RunwayLights(g);
            var xz = lights.Select(l => new Vector2(l.X, l.Z)).ToList();
            var box = xz.Aggregate(new Rect2(xz[0], Vector2.Zero), (r, p) => r.Expand(p));
            // A light a runway quad a side, less the taxiway's mouth; the two rows 64 m less twice the 3 m inset apart.
            Assert.True(lights.Count == (2 * runway) - 1, $"seed {seed} turn {pins[0].Rotation}: {lights.Count} light(s)");
            Assert.Equal(58f, MathF.Min(box.Size.X, box.Size.Y), 0.01f);
            Assert.Equal((runway - 1) * 64f, MathF.Max(box.Size.X, box.Size.Y), 0.01f);
            Assert.All(xz, p => Assert.True(g.PavedNear(p.X, p.Y, 0f), $"seed {seed}: a light off the paving at {p}"));
            Assert.All(xz, p => Assert.Contains(xz, o => MathF.Abs(o.DistanceTo(p) - 64f) < 0.01f));
            Assert.All(lights, l => Assert.Equal(g.HeightAt(l.X, l.Z) + 0.5f, l.Y, 0.01f));
        }
    }

    /// <summary>On a generated stage no sortie starts the player or spawns any aircraft under <see cref="LaneClearance"/>
    /// over its ground, across seeds and worlds. The ambush still waits above the start. Every zeppelin, the base defences' and
    /// the hunt's navy hull among them, clears its ground within <see cref="GeneratedSites.HullLook"/>.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void GeneratedSpawnsClearTheirGround() =>
        SpawnsClear(new ulong[] { 1, 2, 3, 4, 5, 7, 8, 10, 30, 108, 176 }, minFlown: 25, minHulls: 10);

    /// <summary><see cref="GeneratedSpawnsClearTheirGround"/> over the first 40 career seeds. Release tier: about 30 s, over the
    /// landing gate's unit budget. The default tier's slice keeps every job type and the seeds that once started low.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void GeneratedSpawnsClearTheirGroundOverManySeeds() =>
        SpawnsClear(Enumerable.Range(1, 40).Select(s => (ulong)s).Append(108UL).Append(176UL).ToArray(), minFlown: 70, minHulls: 20);

    /// <summary>A seed launch on the generated stage keeps the borrowed chapter and starts at the
    /// sortie's own start, not the stage's override over the middle.</summary>
    [Fact]
    public void ASeedLaunchKeepsTheBorrowedChapterAndItsOwnStart()
    {
        var spec = CareerSorties.ResolveSpec(Spec.SessionSpec.Parse(new[] { "--career-seed=70", "--stage=generated:desert,1" }));
        Assert.Equal(Chapter, spec.World.Chapter);
        Assert.Equal(1, spec.World.GeneratedSeed);
        Assert.Null(spec.Placement.SpawnAt);
        Assert.NotNull(Spec.SessionSpec.Parse(new[] { "--stage=generated:desert,1" }).Placement.SpawnAt);
    }

    // Every sortie the career seeds and each base defence kind generate on worlds 1 to 3, each spawn checked against its ground.
    private static void SpawnsClear(ulong[] seeds, int minFlown, int minHulls)
    {
        var tiles = TileSolverTests.Desert;
        var aces = AceNames.Load(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_ace_names.json"));
        int flown = 0, thirds = 0, hulls = 0;
        for (int world = 1; world <= 3; world++)
        {
            var open = GeneratedWorld.Solve(tiles, world)!;
            var openSites = GeneratedSites.From(open, hulls: Borrowed);
            // Seeds 8, 108 and 176 started a strike or ground defence under 30 m over the ground, 108 under it on world 3.
            // A base defence of each kind too: the ambush's raiders, the collectors and the hunt with its navy hull.
            var jobs = seeds.Select(s => (s, ContractBoard.FirstOffer(s), DefenceKind.Ambush))
                .Concat(Enum.GetValues<DefenceKind>().Select(kind => (1UL, ContractBoard.FirstOffer(1) with { Job = JobType.Defence }, kind)));
            foreach (var (seed, contract, kind) in jobs)
            {
                var grid = contract.Job == JobType.Strike ? GeneratedWorld.Solve(tiles, world, GeneratedSites.PinsFor(contract, tiles))! : open;
                var sites = grid == open ? openSites : GeneratedSites.From(grid);
                var mission = CareerSorties.Generate(Chapter, contract, sites, 1, aces, defence: kind);
                if (mission == null)
                {
                    continue;
                }
                flown++;
                mission = CareerSorties.Lifted(mission, grid, ambush: true, contract.TargetFaction);
                // Every third party, the camera plane and a double-cross, lifted again as TryCreate does once they are added.
                string rival = Factions.Shipped.All.First(f => f.Kind == FactionKind.PirateGang && f.Id != contract.TargetFaction).Id;
                mission = MissionGenerator.WithThirdParties(mission, contract with { Support = contract.EmployerFaction != null }, Heat.Max, rival, Rival.MaxGrudge, fame: 100);
                mission = CareerSorties.Lifted(MissionGenerator.WithDoubleCross(MissionGenerator.WithCameraPlane(mission), contract.EmployerFaction), grid, ambush: false);
                float Over(Vector3 p) => p.Y - grid.HeightAt(p.X, p.Z);
                Assert.True(Over(mission.PlayerStart) >= LaneClearance - 0.01f, $"world {world} seed {seed} {contract.Job}: start {Over(mission.PlayerStart):0} m over its ground");
                Assert.All(mission.Enemies, e => Assert.True(Over(e.Position) >= LaneClearance - 0.01f, $"world {world} seed {seed} {contract.Job}: {e.Wave} enemy {Over(e.Position):0} m over its ground"));
                Assert.All(mission.ThirdParties, e => Assert.True(Over(e.Position) >= LaneClearance - 0.01f, $"world {world} seed {seed} {contract.Job}: {e.Wave} third party {Over(e.Position):0} m over its ground"));
                Assert.All(mission.Enemies.Where(e => e.Wave == EnemyWave.Ambush), e => Assert.True(e.Position.Y > mission.PlayerStart.Y));
                thirds += mission.ThirdParties.Count;
                foreach (var hull in new[] { mission.Zeppelin, mission.Client, mission.EnemyZeppelin }.OfType<ZeppelinSite>())
                {
                    AssertClear(grid, hull.Position, GeneratedSites.HullLook, $"world {world} seed {seed} {contract.Job}: {hull.Node}");
                    hulls++;
                }
            }
        }
        Assert.True(flown > minFlown && thirds > flown && hulls > minHulls, $"only {flown} sorties generated, {thirds} third-party planes, {hulls} zeppelins");
    }

    // The airfield has one control tower, off the paving with its front to the runway. Its hulls keep off
    // the paving, the runway's line out past both ends, each hideout strip's approach and every route a plane flies.
    private static void TowerKeepsClear(GeneratedWorld.Grid grid, Rect2 site, string label)
    {
        var tower = Assert.Single(grid.Objects, o => o.Name == "control_tower");
        var at = new Vector2(tower.Position.X, tower.Position.Z);
        Assert.True(tower.Kind == SeamTiles.TileObject.ModelKind && site.HasPoint(at), $"{label}: the tower is a {tower.Kind} at {at}");

        // The hulls as the world stands them: how far they reach from the tower's point, and their top.
        var hull = GeneratedWorld.Stand(GeneratedCatalogueTests.Box(tower.Name, n => n == "near0"), tower, grid.HeightAt)
            * GeneratedCatalogueTests.Box(tower.Name, n => n.StartsWith("collision", StringComparison.Ordinal));
        float reach = new[] { hull.Position, hull.End, new(hull.Position.X, 0f, hull.End.Z), new(hull.End.X, 0f, hull.Position.Z) }
            .Max(c => new Vector2(c.X, c.Z).DistanceTo(at));
        Assert.True(reach <= tower.Radius && hull.Size.Y is > 15f and < 25f, $"{label}: hulls {reach:0.0} m out of the {tower.Radius:0} the tile keeps, {hull.Size.Y:0.0} m high");
        Assert.False(grid.PavedNear(at.X, at.Y, reach + 40f), $"{label}: the tower within 40 m of the paving");

        var lights = GeneratedSettlements.RunwayLights(grid).Select(l => new Vector2(l.X, l.Z)).ToList();
        var runway = lights.Aggregate(new Rect2(lights[0], Vector2.Zero), (r, p) => r.Expand(p));
        var across = runway.Size.X > runway.Size.Y ? new Vector2(0f, runway.GetCenter().Y - at.Y) : new Vector2(runway.GetCenter().X - at.X, 0f);
        Assert.True(across.Length() - reach > 200f, $"{label}: the tower {across.Length():0} m off the runway's line");
        float turn = Mathf.DegToRad(tower.Heading);
        Assert.True(new Vector2(-MathF.Sin(turn), MathF.Cos(turn)).Dot(across.Normalized()) > 0.99f, $"{label}: heading {tower.Heading:0} turns its front off the runway");

        Assert.All(grid.Camps.Where(c => c.Strip != null), c =>
            Assert.True(c.Strip!.Value.Outside(at, c.Overrun + grid.Profile.Camps.ApproachMetres) > reach + 40f, $"{label}: the tower on a strip's approach"));
        var routes = GeneratedSites.From(grid, hulls: Borrowed).Routes;
        Assert.NotEmpty(routes);
        Assert.All(routes, r => Assert.All(r.Edges, e =>
        {
            for (float f = 0f; f <= 1f; f += 0.05f)
            {
                var p = r.Points[e.A].Lerp(r.Points[e.B], f);
                Assert.True(new Vector2(p.X, p.Z).DistanceTo(at) - reach > 100f || p.Y - hull.End.Y > 100f, $"{label}: {r.Net} at {p} by the tower");
            }
        }));
    }

    // The airfield's nodes the apron runs under: the sound stages, the hangars, the brick sheds and the lamps before them.
    private static bool OnApron(string name) =>
        name.StartsWith("filmbuild08", StringComparison.Ordinal) || name.StartsWith("aphngr", StringComparison.Ordinal)
        || name.StartsWith("apbuild01", StringComparison.Ordinal) || name.StartsWith("ap_lightpole", StringComparison.Ordinal);

    // A one-cell world1 over C2's area with the desert's three ground materials, for Apply.
    private static GameZ World(out GameZNode world)
    {
        var gz = new GameZ();
        foreach (var name in new[] { "terpat04.tif", "terpat01.tif", "cliff01.tif" })
        {
            gz.Materials.Add(new GameZMaterial { TextureName = name });
            var mesh = new GameZMesh();
            mesh.Vertices.Add(Vector3.Zero);
            var poly = new GameZPolygon { MaterialIndex = gz.Materials.Count - 1 };
            poly.VertexIndices.Add(0);
            mesh.Polygons.Add(poly);
            gz.Meshes.Add(mesh);
        }
        world = new GameZNode
        {
            Kind = "World",
            Name = "world1",
            Index = 0,
            HasArea = true,
            PartitionCols = 1,
            PartitionRows = 1,
            PartitionCellX = 12288f,
            PartitionCellZ = 12288f,
            PartitionOriginX = -12288f,
            PartitionOriginZ = 0f,
            PartitionCellNodes = new() { new() },
            PartitionNodes = new(),
        };
        gz.Nodes.Add(world);
        return gz;
    }

    // A route is one connected network, no leg longer than twice the ground it reads, every leg clear of the ground under it.
    private static void AssertFlyable(RouteSite r, Func<float, float, float> ground)
    {
        Assert.True(r.Length >= GeneratedSites.MinRouteMetres, $"{r.Net} is {r.Length:0} m");
        var reached = new HashSet<int> { 0 };
        for (int grown = 1; grown > 0;)
        {
            grown = r.Edges.Count(e => reached.Contains(e.A) != reached.Contains(e.B) && reached.Add(reached.Contains(e.A) ? e.B : e.A));
        }
        Assert.Equal(r.Points.Count, reached.Count);
        foreach (var (a, b) in r.Edges)
        {
            var (p, q) = (r.Points[a], r.Points[b]);
            Assert.True(new Vector2(p.X - q.X, p.Z - q.Z).Length() <= 2f * GeneratedSites.LaneLook, $"{r.Net} leg {p} to {q}");
            for (float f = 0f; f <= 1f; f += 0.05f)
            {
                var at = p.Lerp(q, f);
                Assert.True(at.Y >= MathF.Max(0f, ground(at.X, at.Z)) + LaneClearance - 0.01f, $"{r.Net} at {at} over {ground(at.X, at.Z):0}");
            }
        }
    }

    // A point clears all ground within look of it, sampled finer than the mesh's vertices, by the lanes' clearance.
    private static void AssertClear(GeneratedWorld.Grid grid, Vector3 p, float look, string what)
    {
        float top = 0f;
        for (float dz = -look; dz <= look; dz += 50f)
        {
            for (float dx = -look; dx <= look; dx += 50f)
            {
                top = MathF.Max(top, grid.HeightAt(p.X + dx, p.Z + dz));
            }
        }
        Assert.True(p.Y >= top + LaneClearance - 0.01f, $"{what} at {p} over ground up to {top:0}");
    }

    private static bool Rock(float x, float z) => x < 0f && z > 2000f;

    private sealed class Ground : IGroundProbe
    {
        public GroundSample? Sample(float x, float z) => new GroundSample(x < 0f ? 100f : 100f + (x * 0.577f), false);

        public bool Occupied(float x, float z, float radius) => false;
    }
}
