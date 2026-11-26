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
        var world = new GameZNode
        {
            Kind = "World", Name = "world1", Index = 0, HasArea = true, PartitionCols = 1, PartitionRows = 1,
            PartitionCellX = 12288f, PartitionCellZ = 12288f, PartitionOriginX = -12288f, PartitionOriginZ = 0f,
            PartitionCellNodes = new() { new() }, PartitionNodes = new(),
        };
        gz.Nodes.Add(world);
        GeneratedWorld.Apply(gz, 1, TileSolverTests.Desert);
        var chunk = gz.Meshes[gz.Nodes[world.PartitionCellNodes![100][0]].MeshIndex];
        Assert.All(chunk.Vertices, v => Assert.Equal(v.Y, grid.HeightAt(v.X, v.Z), 2));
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

    private static bool Rock(float x, float z) => x < 0f && z > 2000f;

    private sealed class Ground : IGroundProbe
    {
        public GroundSample? Sample(float x, float z) => new GroundSample(x < 0f ? 100f : 100f + (x * 0.577f), false);

        public bool Occupied(float x, float z, float radius) => false;
    }
}
