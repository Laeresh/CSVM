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
    /// <summary>The stage spec reads a desert with or without a seed, and nothing else.</summary>
    [Fact]
    public void TheSpecNamesTheDesertAndItsSeed()
    {
        Assert.Equal(42, GeneratedWorld.ParseSeed("desert,42"));
        Assert.Equal(1, GeneratedWorld.ParseSeed("Desert"));
        Assert.Null(GeneratedWorld.ParseSeed("plains,3"));
        Assert.Null(GeneratedWorld.ParseSeed("desert,x"));
    }

    /// <summary>The old tile leaves the grid and the marker moves into the chunk under it. Every
    /// chunk is one cell of upward ground in the chapter's own materials.</summary>
    [Fact]
    public void TheGroundIsReplacedAndTheMarkersKept()
    {
        var gz = HandBuiltWorld(out var world, out int tile, out int marker);
        GeneratedWorld.Apply(gz, 3);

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
        Assert.Equal(new HashSet<int> { 1, 2, 3 }, used);
    }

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
