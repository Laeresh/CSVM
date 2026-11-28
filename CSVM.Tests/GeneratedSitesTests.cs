using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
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

    /// <summary>Candidates stand only on flat ground that is not rock, inside the area. Every route is a
    /// joined network of loops inside its window, each point clear of the ground under it.</summary>
    [Fact]
    public void CandidatesStandOnFlatGroundAndLanesStayInside()
    {
        var catalogue = GeneratedSites.Build(Lanes, new Ground(), Rock, Area);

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
        Assert.Contains(catalogue.Routes.SelectMany(r => r.Points), p => p.X < -400f && MathF.Abs(p.Y - 100f - GeneratedSites.LaneClearance) < 0.01f);
        Assert.Contains(catalogue.Routes.SelectMany(r => r.Points), p => p.X > 2000f && p.Y > 1200f);
        Assert.Empty(catalogue.Spawns);
        Assert.Null(catalogue.Mooring);
    }

    /// <summary>Over the borrowed chapter both jobs generate from these sites. A strike's targets
    /// are flat candidates, and C2 has no gun model, so it buys no flak.</summary>
    [Fact]
    public void BothJobsGenerateOverTheSites()
    {
        var catalogue = GeneratedSites.Build(Lanes, new Ground(), Rock, Area);
        for (ulong seed = 1; seed <= 5; seed++)
        {
            var patrol = CareerDirector.Generate(GeneratedWorld.Chapter, new Contract(0, JobType.Patrol, EmployerKind.Broker, 3, 0, 0, 0, seed), catalogue, 1);
            Assert.NotNull(patrol);
            Assert.Contains(catalogue.Routes, r => r.Net == patrol!.Route);

            var strike = CareerDirector.Generate(GeneratedWorld.Chapter, new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, seed), catalogue, 1);
            Assert.NotNull(strike);
            Assert.NotEmpty(strike!.Targets);
            Assert.DoesNotContain(strike.Targets, t => t.Prefab == MissionGenerator.FlakPrefab);
            Assert.All(strike.Targets, t => Assert.Contains(catalogue.GroundCandidates, c => c.X == t.X && c.Z == t.Z));
            Assert.Null(strike.Zeppelin);
        }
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

        float landward = GeneratedWorld.Centre.Y - grid.HalfExtent + ((GeneratedWorld.BorderCells + GeneratedWorld.CoastCells) * GeneratedWorld.ChunkMetres);
        for (ulong seed = 1; seed <= 5; seed++)
        {
            var contract = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, seed);
            var site = Assert.Single(GeneratedWorld.Solve(tiles, 3, GeneratedSites.PinsFor(contract, tiles, coast: true), coast: true)!.Pinned);
            Assert.True(site.Position.Y >= landward, $"base at {site}");
        }

        var spec = Spec.SessionSpec.Parse(new[] { "--stage=generated:desert-coast,3" });
        Assert.Equal((3, true), (spec.GeneratedSeed, spec.GeneratedCoast));
        Assert.False(Spec.SessionSpec.Parse(new[] { "--stage=generated:desert,3" }).GeneratedCoast);
    }

    /// <summary>A strike pins the airfield inside the repeated border, and its targets stand on its level pad,
    /// off the paving and the buildings. Its paving is level within 0.5 m. The world build, solving with the same
    /// pins, lays the ground the catalogue read. A patrol pins nothing.</summary>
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

            var catalogue = GeneratedSites.From(grid);
            Assert.True(catalogue.GroundCandidates.Count >= 4, $"only {catalogue.GroundCandidates.Count} candidates on the base");
            Assert.All(catalogue.GroundCandidates, c =>
                Assert.True(new Vector2(c.X, c.Z).DistanceTo(site.GetCenter()) <= GeneratedSites.BaseRadius && !grid.RockAt(c.X, c.Z)));
            // The base's buildings stand on the pad, and no candidate's footprint reaches the ground one covers.
            Assert.Contains(grid.Objects, o => site.HasPoint(new Vector2(o.Position.X, o.Position.Z)));
            Assert.All(catalogue.GroundCandidates, c => Assert.All(grid.Objects, o =>
                Assert.True(new Vector2(c.X - o.Position.X, c.Z - o.Position.Z).Length() >= o.Radius + 19f, $"candidate ({c.X:0},{c.Z:0}) on {o.Name}")));
            var strike = CareerDirector.Generate(GeneratedWorld.Chapter, contract, catalogue, 1);
            Assert.NotNull(strike);
            Assert.All(strike!.Targets, t => Assert.True(new Vector2(t.X, t.Z).DistanceTo(site.GetCenter()) <= GeneratedSites.BaseRadius));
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
            Assert.All(grid.Objects.Where(o => site.HasPoint(new Vector2(o.Position.X, o.Position.Z))), o => Assert.False(grid.PavedNear(o.Position.X, o.Position.Z, 1f), $"{o.Name} on the paving"));

            if (seed == 1)
            {
                var gz = World(out var world);
                GeneratedWorld.Apply(gz, 1, tiles, pins);
                Assert.All(world.PartitionCellNodes!, cell =>
                    Assert.All(gz.Meshes[gz.Nodes[cell[0]].MeshIndex].Vertices, v => Assert.Equal(v.Y, grid.HeightAt(v.X, v.Z), 2)));
            }
        }
    }

    /// <summary>On a generated stage no sortie starts the player or spawns any aircraft under <see cref="GeneratedSites.LaneClearance"/>
    /// over its ground, across seeds and worlds. The ambush still waits above the start.</summary>
    [Fact]
    public void GeneratedSpawnsClearTheirGround()
    {
        var tiles = TileSolverTests.Desert;
        var aces = AceNames.Load(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_ace_names.json"));
        int flown = 0, thirds = 0;
        for (int world = 1; world <= 3; world++)
        {
            var open = GeneratedWorld.Solve(tiles, world)!;
            var openSites = GeneratedSites.From(open);
            // Seeds 8, 108 and 176 started a strike or ground defence under 30 m over the ground, 108 under it on world 3.
            foreach (ulong seed in Enumerable.Range(1, 40).Append(108).Append(176).Select(s => (ulong)s))
            {
                var contract = ContractBoard.FirstOffer(seed);
                var grid = contract.Job == JobType.Strike ? GeneratedWorld.Solve(tiles, world, GeneratedSites.PinsFor(contract, tiles))! : open;
                var mission = CareerDirector.Generate(GeneratedWorld.Chapter, contract, grid == open ? openSites : GeneratedSites.From(grid), 1, aces);
                if (mission == null)
                {
                    continue;
                }
                flown++;
                mission = CareerDirector.Lifted(mission, grid, ambush: true, contract.TargetFaction);
                // Every third party, the camera plane and a double-cross, lifted again as TryCreate does once they are added.
                string rival = Factions.Shipped.All.First(f => f.Kind == FactionKind.PirateGang && f.Id != contract.TargetFaction).Id;
                mission = MissionGenerator.WithThirdParties(mission, contract with { Support = contract.EmployerFaction != null }, Heat.Max, rival, Rival.MaxGrudge, fame: 100);
                mission = CareerDirector.Lifted(MissionGenerator.WithDoubleCross(MissionGenerator.WithCameraPlane(mission), contract.EmployerFaction), grid, ambush: false);
                float Over(Vector3 p) => p.Y - grid.HeightAt(p.X, p.Z);
                Assert.True(Over(mission.PlayerStart) >= GeneratedSites.LaneClearance - 0.01f, $"world {world} seed {seed} {contract.Job}: start {Over(mission.PlayerStart):0} m over its ground");
                Assert.All(mission.Enemies, e => Assert.True(Over(e.Position) >= GeneratedSites.LaneClearance - 0.01f, $"world {world} seed {seed} {contract.Job}: {e.Wave} enemy {Over(e.Position):0} m over its ground"));
                Assert.All(mission.ThirdParties, e => Assert.True(Over(e.Position) >= GeneratedSites.LaneClearance - 0.01f, $"world {world} seed {seed} {contract.Job}: {e.Wave} third party {Over(e.Position):0} m over its ground"));
                Assert.All(mission.Enemies.Where(e => e.Wave == EnemyWave.Ambush), e => Assert.True(e.Position.Y > mission.PlayerStart.Y));
                thirds += mission.ThirdParties.Count;
            }
        }
        Assert.True(flown > 60 && thirds > flown, $"only {flown} sorties generated, {thirds} third-party planes");
    }

    /// <summary>A seed launch on the generated stage keeps the borrowed chapter and starts at the
    /// sortie's own start, not the stage's override over the middle.</summary>
    [Fact]
    public void ASeedLaunchKeepsTheBorrowedChapterAndItsOwnStart()
    {
        var spec = CareerDirector.ResolveSpec(Spec.SessionSpec.Parse(new[] { "--career-seed=70", "--stage=generated:desert,1" }));
        Assert.Equal(GeneratedWorld.Chapter, spec.Chapter);
        Assert.Equal(1, spec.GeneratedSeed);
        Assert.Null(spec.SpawnAt);
        Assert.NotNull(Spec.SessionSpec.Parse(new[] { "--stage=generated:desert,1" }).SpawnAt);
    }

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
                Assert.True(at.Y >= MathF.Max(0f, ground(at.X, at.Z)) + GeneratedSites.LaneClearance - 0.01f, $"{r.Net} at {at} over {ground(at.X, at.Z):0}");
            }
        }
    }

    private static bool Rock(float x, float z) => x < 0f && z > 2000f;

    private sealed class Ground : IGroundProbe
    {
        public GroundSample? Sample(float x, float z) => new GroundSample(x < 0f ? 100f : 100f + (x * 0.577f), false);

        public bool Occupied(float x, float z, float radius) => false;
    }
}
