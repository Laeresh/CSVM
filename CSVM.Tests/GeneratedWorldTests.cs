using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The generated world's swap (<see cref="GeneratedWorld"/>) on a hand-built world. The
/// ground leaves the partition, markers stay, and chunks fill a 16 km grid. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedWorldTests
{
    /// <summary>The stage spec reads a desert, landlocked or with a coast, with or without a seed, and nothing else.</summary>
    [Fact]
    public void TheSpecNamesTheDesertAndItsSeed()
    {
        Assert.Equal((42, false), GeneratedWorld.Parse("desert,42"));
        Assert.Equal((1, false), GeneratedWorld.Parse("Desert"));
        Assert.Equal((7, true), GeneratedWorld.Parse("desert-coast,7"));
        Assert.Equal((1, true), GeneratedWorld.Parse("Desert-Coast"));
        Assert.Null(GeneratedWorld.Parse("plains,3"));
        Assert.Null(GeneratedWorld.Parse("desert,x"));
    }

    /// <summary>A coastal world's sea polygons are C2's sea material, flat at y = 0, at the repeat and tint C2's own
    /// sea polygons draw. The -z strip is all sea, and the land past the coast cells has none.</summary>
    [Fact]
    public void ACoastalWorldDrawsItsSeaAsTheChaptersSea()
    {
        var gz = HandBuiltWorld(out var world, out _, out int marker);
        gz.Materials.Add(new GameZMaterial { TextureName = "water1.tif" });
        int water = gz.Materials.Count - 1;
        var sea = new GameZMesh();
        sea.Vertices.Add(new Vector3(0f, 0f, 0f));
        sea.Vertices.Add(new Vector3(300f, 0f, 400f));
        var tint = new Color(0.5f, 0.6f, 0.7f);
        var poly = new GameZPolygon { MaterialIndex = water, UvCoords = new List<Vector2> { Vector2.Zero, new(1f, 0f) }, VertexColors = new List<Color> { tint, tint } };
        poly.VertexIndices.AddRange(new[] { 0, 1 });
        sea.Polygons.Add(poly);
        gz.Meshes.Add(sea);

        GeneratedWorld.Apply(gz, 2, TileSolverTests.Desert, null, coast: true);
        var grid = gz.Generated!;
        Assert.True(grid.WaterQuads > 0);
        int quads = 0;
        foreach (var idx in world.PartitionNodes!.Where(i => i != marker))
        {
            var mesh = gz.Meshes[gz.Nodes[idx].MeshIndex];
            foreach (var p in mesh.Polygons.Where(p => p.MaterialIndex == water))
            {
                quads++;
                Assert.Null(p.OverlayPasses);
                var (a, b) = (mesh.Vertices[p.VertexIndices[0]], mesh.Vertices[p.VertexIndices[1]]);
                Assert.All(p.VertexIndices, v => Assert.Equal(0f, mesh.Vertices[v].Y));
                Assert.Equal(500f, a.DistanceTo(b) / (p.UvCoords![1] - p.UvCoords[0]).Length(), 0.01);
                Assert.All(p.VertexColors!, c => Assert.Equal(tint, c));
            }
        }
        // Every sea quad, and the shore quads dipping under the sea.
        Assert.True(quads > grid.WaterQuads, $"{quads} sea polygons for {grid.WaterQuads} sea quads");

        float z0 = GeneratedWorld.Centre.Y - grid.HalfExtent, open = GeneratedWorld.BorderCells * GeneratedWorld.ChunkMetres;
        float land = (GeneratedWorld.BorderCells + GeneratedWorld.CoastCells) * GeneratedWorld.ChunkMetres;
        for (float x = GeneratedWorld.Centre.X - grid.HalfExtent + 32f; x < GeneratedWorld.Centre.X + grid.HalfExtent; x += 64f)
        {
            for (float z = z0 + 32f; z < z0 + (2f * grid.HalfExtent); z += 64f)
            {
                if (z < z0 + open)
                    Assert.True(grid.WaterAt(x, z) && grid.HeightAt(x, z) < 0f, $"no open sea at ({x}, {z})");
                else if (z > z0 + land)
                    Assert.False(grid.WaterAt(x, z), $"sea past the coast at ({x}, {z})");
            }
        }
    }

    /// <summary>The old tile leaves the grid and the marker moves into the chunk under it. Every
    /// chunk is one cell of upward ground in the chapter's own materials.</summary>
    [Fact]
    public void TheGroundIsReplacedAndTheMarkersKept()
    {
        var gz = HandBuiltWorld(out var world, out int tile, out int marker);
        GeneratedWorld.Apply(gz, 3, TileSolverTests.Desert);

        int cells = GeneratedWorld.ChunksPerSide * GeneratedWorld.ChunksPerSide;
        Assert.Equal(cells, world.PartitionCellNodes!.Count);
        Assert.DoesNotContain(tile, world.PartitionNodes!);
        Assert.Contains(marker, world.PartitionNodes!);
        Assert.Equal(cells + 1, world.PartitionNodes!.Count);
        Assert.Equal(GeneratedWorld.ChunksPerSide * GeneratedWorld.ChunkMetres, world.AreaRight - world.AreaLeft);

        var used = new HashSet<int>();
        foreach (var idx in world.PartitionNodes.Where(i => i != marker))
        {
            var mesh = gz.Meshes[gz.Nodes[idx].MeshIndex];
            foreach (var p in mesh.Polygons)
            {
                used.Add(p.MaterialIndex);
                var a = mesh.Vertices[p.VertexIndices[0]];
                var b = mesh.Vertices[p.VertexIndices[1]] - a;
                var c = mesh.Vertices[p.VertexIndices[2]] - a;
                Assert.True((b.Z * c.X) - (b.X * c.Z) > 0f, "a chunk polygon faces down");
            }
        }
        // Sand, scrub and rock, and the bare sand and scrub the density noise paints (6, 7).
        Assert.Subset(new HashSet<int> { 1, 2, 3, 6, 7 }, used);
        Assert.Subset(used, new HashSet<int> { 1, 2, 3, 6 });
    }

    /// <summary>The swap leaves its grid on the gamez with the stone shapes beside the chunks, every stone face turned
    /// outward. The grid's height read lies on the chunk's own triangles inside a quad, not only at its corners.</summary>
    [Fact]
    public void TheGridAndItsStonesRideTheGamez()
    {
        var gz = HandBuiltWorld(out var world, out _, out int marker);
        GeneratedWorld.Apply(gz, 3, TileSolverTests.Desert);
        var grid = gz.Generated!;

        Assert.Equal(GeneratedStones.Variants, grid.StoneMeshes.Count);
        foreach (int index in grid.StoneMeshes)
        {
            var mesh = gz.Meshes[index];
            var middle = mesh.Vertices.Aggregate(Vector3.Zero, (a, b) => a + b) / mesh.Vertices.Count;
            Assert.Equal(20, mesh.Polygons.Count);
            Assert.All(mesh.Polygons, p =>
            {
                Assert.Equal(3, p.MaterialIndex);
                var (a, b, c) = (mesh.Vertices[p.VertexIndices[0]], mesh.Vertices[p.VertexIndices[1]], mesh.Vertices[p.VertexIndices[2]]);
                Assert.True((b - a).Cross(c - a).Dot(((a + b + c) / 3f) - middle) > 0f, "a stone face turns inward");
            });
        }

        // Each quad is two triangles, (c0, c1, c2) and (c0, c2, c3); a point inside either lies on its plane.
        var chunk = gz.Meshes[gz.Nodes[world.PartitionNodes!.First(i => i != marker)].MeshIndex];
        foreach (var p in chunk.Polygons.Take(200))
        {
            var c = p.VertexIndices.Select(i => chunk.Vertices[i]).ToArray();
            foreach (var (u, v, w) in new[] { (0, 1, 2), (0, 2, 3) })
            {
                var at = (c[u] * 0.2f) + (c[v] * 0.3f) + (c[w] * 0.5f);
                Assert.Equal(at.Y, grid.HeightAt(at.X, at.Z), 0.01);
            }
        }
    }

    /// <summary>World-scale noise reads the border block's two sides alike, so where the
    /// continuation repeats the block its copies meet; inside, positions pass unchanged.</summary>
    [Fact]
    public void TheBorderFoldReadsTheBlocksSidesAlike()
    {
        const float half = 8192f, block = 2048f;
        Assert.Equal(GeneratedWorld.FoldBorder(-half, half, block), GeneratedWorld.FoldBorder(-half + block, half, block));
        Assert.Equal(GeneratedWorld.FoldBorder(half, half, block), GeneratedWorld.FoldBorder(half - block, half, block));
        Assert.Equal(1234f, GeneratedWorld.FoldBorder(1234f, half, block));
        Assert.Equal(-half + block - 300f, GeneratedWorld.FoldBorder(-half + 300f, half, block));
    }

    /// <summary>Some 256 m columns and rows of ground draw mirrored. Still every corner where ground
    /// quads meet takes one texture position and one height from all of them, tile edges included,
    /// so no seam opens.</summary>
    [Fact]
    public void MirroredRepeatsMeetWithoutSeams()
    {
        var gz = HandBuiltWorld(out var world, out _, out int marker);
        GeneratedWorld.Apply(gz, 5, TileSolverTests.Desert);

        var heights = new Dictionary<(int, int), float>();
        var at = new Dictionary<(int, int), Vector2>();
        bool forward = false, mirrored = false;
        foreach (var idx in world.PartitionNodes!.Where(i => i != marker))
        {
            var mesh = gz.Meshes[gz.Nodes[idx].MeshIndex];
            foreach (var p in mesh.Polygons.Where(p => p.MaterialIndex != 3))
            {
                var a = mesh.Vertices[p.VertexIndices[0]];
                var d = mesh.Vertices[p.VertexIndices[3]];
                float dudx = (p.UvCoords![3].X - p.UvCoords[0].X) / (d.X - a.X);
                forward |= dudx > 0f;
                mirrored |= dudx < 0f;
                for (int k = 0; k < 4; k++)
                {
                    var v = mesh.Vertices[p.VertexIndices[k]];
                    var key = ((int)MathF.Round(v.X), (int)MathF.Round(v.Z));
                    Assert.Equal(heights.TryAdd(key, v.Y) ? v.Y : heights[key], v.Y);
                    var frac = new Vector2(Wrap(p.UvCoords[k].X), Wrap(p.UvCoords[k].Y));
                    if (at.TryGetValue(key, out var seen))
                    {
                        Assert.True(Near(seen.X, frac.X) && Near(seen.Y, frac.Y), $"seam at {key}: {seen} vs {frac}");
                    }
                    else
                    {
                        at[key] = frac;
                    }
                }
            }
        }
        Assert.True(forward && mirrored, $"forward={forward} mirrored={mirrored}");
    }

    private static float Wrap(float u) => u - MathF.Floor(u);

    // Equal on the unit circle, so 0.9999 and 0.0001 count as the same texel.
    private static bool Near(float a, float b) => MathF.Min(MathF.Abs(a - b), 1f - MathF.Abs(a - b)) < 1e-3f;

    // Materials 1-3 are the desert's (sand, scrub, rock), 0 a building's. One partition cell holds
    // a ground tile and a marker; the world's area is C2's.
    private static GameZ HandBuiltWorld(out GameZNode world, out int tile, out int marker)
    {
        var gz = new GameZ();
        foreach (var name in new[] { "wall.tif", "terpat04.tif", "terpat01.tif", "cliff01.tif" })
        {
            gz.Materials.Add(new GameZMaterial { TextureName = name });
        }
        foreach (int material in new[] { 1, 2, 3 })
        {
            var mesh = new GameZMesh();
            mesh.Vertices.Add(Vector3.Zero);
            var poly = new GameZPolygon { MaterialIndex = material };
            poly.VertexIndices.Add(0);
            mesh.Polygons.Add(poly);
            gz.Meshes.Add(mesh);
        }

        world = new GameZNode
        {
            Kind = "World", Name = "world1", Index = 0, HasArea = true,
            AreaLeft = -12288f, AreaRight = 0f, AreaTop = -12288f, AreaBottom = 0f,
            PartitionCols = 1, PartitionRows = 1, PartitionCellX = 12288f, PartitionCellZ = 12288f,
            PartitionOriginX = -12288f, PartitionOriginZ = 0f,
        };
        gz.Nodes.Add(world);
        tile = 1;
        gz.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "g1", Index = tile, MeshIndex = 0 });
        marker = 2;
        gz.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "player_start", Index = marker });
        world.PartitionCellNodes = new List<List<int>> { new() { tile, marker } };
        world.PartitionNodes = new List<int> { tile, marker };
        return gz;
    }
}
