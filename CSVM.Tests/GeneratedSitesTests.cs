using System;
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
    private const float Altitude = 500f;

    // An 8 km square, flat at 100 m west of x = 0 and a 30 degree ramp east of it. Rock lies north of z = 2000.
    private static readonly Rect2 Area = new(-4096f, -4096f, 8192f, 8192f);

    /// <summary>Candidates stand only on flat ground that is not rock, inside the area. Every lane
    /// is a closed ring at the lanes' height inside the area.</summary>
    [Fact]
    public void CandidatesStandOnFlatGroundAndLanesStayInside()
    {
        var catalogue = GeneratedSites.Build(new Ground(), Rock, Area, Altitude);

        Assert.NotEmpty(catalogue.GroundCandidates);
        Assert.All(catalogue.GroundCandidates, c =>
        {
            Assert.True(c.X < 0f && !Rock(c.X, c.Z), $"candidate on a slope or rock at ({c.X:0},{c.Z:0})");
            Assert.True(Area.HasPoint(new Vector2(c.X, c.Z)));
        });
        Assert.Equal(16, catalogue.Routes.Count);
        Assert.All(catalogue.Routes, r =>
        {
            Assert.Equal(GeneratedSites.LanePoints, r.Points.Count);
            Assert.Equal(GeneratedSites.LanePoints, r.Edges.Count);
            Assert.All(r.Points, p => Assert.True(Area.HasPoint(new Vector2(p.X, p.Z)) && p.Y == Altitude));
        });
        Assert.Empty(catalogue.Spawns);
        Assert.Null(catalogue.Mooring);
    }

    /// <summary>Over the borrowed chapter both jobs generate from these sites. A strike's targets
    /// are flat candidates, and C2 has no gun model, so it buys no flak.</summary>
    [Fact]
    public void BothJobsGenerateOverTheSites()
    {
        var catalogue = GeneratedSites.Build(new Ground(), Rock, Area, Altitude);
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

        Assert.Equal(36, catalogue.Routes.Count);
        Assert.True(catalogue.GroundCandidates.Count > 36, $"only {catalogue.GroundCandidates.Count} flat candidates");
        Assert.All(catalogue.GroundCandidates, c => Assert.True(Inside(c.X, c.Z) && !grid.RockAt(c.X, c.Z)));
        Assert.All(catalogue.Routes.SelectMany(r => r.Points), p => Assert.True(Inside(p.X, p.Z) && p.Y > grid.Highest));
        Assert.Empty(grid.Pinned);

        var gz = World(out var world);
        GeneratedWorld.Apply(gz, 1, TileSolverTests.Desert);
        var chunk = gz.Meshes[gz.Nodes[world.PartitionCellNodes![100][0]].MeshIndex];
        Assert.All(chunk.Vertices, v => Assert.Equal(v.Y, grid.HeightAt(v.X, v.Z), 2));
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

    /// <summary>A strike pins the flat base inside the repeated border, and its targets stand on the
    /// base's flat middle. The world build, solving with the same pins, lays the ground the catalogue read.
    /// A patrol pins nothing.</summary>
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

            if (seed == 1)
            {
                var gz = World(out var world);
                GeneratedWorld.Apply(gz, 1, tiles, pins);
                Assert.All(world.PartitionCellNodes!, cell =>
                    Assert.All(gz.Meshes[gz.Nodes[cell[0]].MeshIndex].Vertices, v => Assert.Equal(v.Y, grid.HeightAt(v.X, v.Z), 2)));
            }
        }
    }

    /// <summary>A seed launch on the generated stage keeps the borrowed chapter and starts at the
    /// sortie's own start, not the stage's override over the middle.</summary>
    [Fact]
    public void ASeedLaunchKeepsTheBorrowedChapterAndItsOwnStart()
    {
        var spec = CareerDirector.ResolveSpec(Spec.SessionSpec.Parse(new[] { "--career-seed=7", "--stage=generated:desert,1" }));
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

    private static bool Rock(float x, float z) => x < 0f && z > 2000f;

    private sealed class Ground : IGroundProbe
    {
        public GroundSample? Sample(float x, float z) => new GroundSample(x < 0f ? 100f : 100f + (x * 0.577f), false);

        public bool Occupied(float x, float z, float radius) => false;
    }
}
