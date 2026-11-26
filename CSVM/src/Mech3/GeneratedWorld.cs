using System;
using System.Collections.Generic;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// The <c>--stage=generated:desert,&lt;seed&gt;</c> prototype: C2's decoded world with its ground
/// swapped for a <see cref="DesertTerrain"/> before anything is built. The chunks are ordinary
/// gamez meshes in <c>world1</c>'s partition grid, painted with C2's own terrain materials. The
/// sky, weather, colliders, clutter stamps and Rich vegetation build over them unchanged.
/// </summary>
public static class GeneratedWorld
{
    /// <summary>The chapter whose world, textures and sky the desert borrows.</summary>
    public const string Chapter = "C2";

    /// <summary>The one biome the prototype knows.</summary>
    public const string Biome = "desert";

    /// <summary>Chunks along one side; each is one partition cell.</summary>
    public const int ChunksPerSide = 16;

    /// <summary>A chunk's side, metres: the original worlds' 1024 m partition cell.</summary>
    public const float ChunkMetres = 1024f;

    /// <summary>Metres between mesh vertices. Finer than the original's 256 m polygons, so a
    /// mesa side can stand steep.</summary>
    public const float MeshMetres = 64f;

    /// <summary>Where a flight starts when nothing placed it: over the middle, above the mesas.</summary>
    public const float SpawnAltitude = 600f;

    /// <summary>C2's <c>world1</c> area is -12288..0 on both axes; the desert is centred on it.</summary>
    public static readonly Vector2 Centre = new(-6144f, -6144f);

    private const float HeightSpacing = 32f;
    private const float MetresPerRepeat = 256f;
    private const float CliffMetresPerRepeat = 190f;
    private const float CliffSlope = 0.7f;
    private const float MesaTopRise = 60f;
    private const float WashScrub = 0.4f;
    private const float ShadeFloor = 0.25f;

    // Clutter stamps at integer UV points under a strict edge test. Offset from the vertex grid,
    // or every stamp would fall on an edge.
    private static readonly Vector2 UvOffset = new(0.37f, 0.61f);

    // A fixed afternoon sun for the baked corner shade, which the original bakes per tile.
    private static readonly Vector3 SunDir = new Vector3(-0.5f, 0.75f, 0.45f).Normalized();

    private static readonly (int Dx, int Dz)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    internal enum Ground
    {
        Sand,
        Scrub,
        Rock,
    }

    /// <summary>Reads a <c>desert,&lt;seed&gt;</c> stage spec (the part after <c>generated:</c>).
    /// Null when the biome is not the desert or the seed is not an integer.</summary>
    public static int? ParseSeed(string spec)
    {
        var parts = spec.Split(',', 2);
        if (!string.Equals(parts[0].Trim(), Biome, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        if (parts.Length == 1)
        {
            return 1;
        }
        return int.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out int seed) ? seed : null;
    }

    /// <summary>Swaps <paramref name="gamez"/>'s ground for the desert of <paramref name="seed"/>,
    /// in place. ⚠ Only on a private decode: the chapter's shared one is read-only.</summary>
    public static GameZ? Apply(GameZ? gamez, int seed)
    {
        if (gamez?.FindByName("world1") is not { Kind: "World", HasArea: true } world
            || world.PartitionCellNodes is not { } oldCells)
        {
            Log.Error("world", $"generated world: {Chapter} has no world1 partition grid to replace, building it unchanged");
            return gamez;
        }

        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        var palette = new Palette(
            MostUsedMaterial(gamez, "terpat04"),
            MostUsedMaterial(gamez, "terpat01"),
            MostUsedMaterial(gamez, "cliff01"),
            MostUsedMaterial(gamez, "terpat01_trans2"),
            MostUsedMaterial(gamez, "cliff01_trans1"));
        if (palette.Sand < 0 || palette.Scrub < 0 || palette.Rock < 0)
        {
            Log.Error("world", $"generated world: {Chapter} lacks a ground material ({palette}), building it unchanged");
            return gamez;
        }

        float half = ChunksPerSide * ChunkMetres * 0.5f;
        var terrain = DesertTerrain.Generate(seed, half, HeightSpacing);
        long generated = System.Diagnostics.Stopwatch.GetTimestamp();

        float left = Centre.X - half;
        float highZ = Centre.Y + half;
        var cells = new List<List<int>>(ChunksPerSide * ChunksPerSide);
        for (int row = 0; row < ChunksPerSide; row++)
        {
            for (int col = 0; col < ChunksPerSide; col++)
            {
                var mesh = BuildChunk(terrain, col, row, palette);
                gamez.Meshes.Add(mesh);
                var node = new GameZNode
                {
                    Kind = "Object3d",
                    Name = $"gen_{col:00}_{row:00}",
                    MeshIndex = gamez.Meshes.Count - 1,
                    Index = gamez.Nodes.Count,
                };
                gamez.Nodes.Add(node);
                cells.Add(new List<int> { node.Index });
            }
        }

        // Markers (spawn points, AI paths, danger zones, rearm nodes) carry no geometry and keep
        // their place. Every tile, building and vehicle in the partition is dropped.
        int kept = 0, dropped = 0;
        var keptSeen = new HashSet<int>();
        for (int k = 0; k < oldCells.Count; k++)
        {
            float x = world.PartitionOriginX + (((k % world.PartitionCols) + 0.5f) * world.PartitionCellX);
            float z = world.PartitionOriginZ - (((k / world.PartitionCols) + 0.5f) * world.PartitionCellZ);
            int col = Math.Clamp((int)MathF.Floor((x - left) / ChunkMetres), 0, ChunksPerSide - 1);
            int row = Math.Clamp((int)MathF.Floor((highZ - z) / ChunkMetres), 0, ChunksPerSide - 1);
            foreach (int idx in oldCells[k])
            {
                if (HasGeometry(gamez, idx))
                {
                    dropped += keptSeen.Contains(idx) ? 0 : 1;
                    continue;
                }
                cells[(row * ChunksPerSide) + col].Add(idx);
                kept += keptSeen.Add(idx) ? 1 : 0;
            }
        }

        var flat = new List<int>();
        var seen = new HashSet<int>();
        foreach (var cell in cells)
        {
            foreach (int idx in cell)
            {
                if (seen.Add(idx))
                {
                    flat.Add(idx);
                }
            }
        }

        world.AreaLeft = left;
        world.AreaRight = Centre.X + half;
        world.AreaTop = Centre.Y - half;
        world.AreaBottom = highZ;
        world.PartitionCols = ChunksPerSide;
        world.PartitionRows = ChunksPerSide;
        world.PartitionOriginX = left;
        world.PartitionOriginZ = highZ;
        world.PartitionCellX = ChunkMetres;
        world.PartitionCellZ = ChunkMetres;
        world.PartitionCellNodes = cells;
        world.PartitionNodes = flat;

        var end = System.Diagnostics.Stopwatch.GetTimestamp();
        double heightsMs = System.Diagnostics.Stopwatch.GetElapsedTime(start, generated).TotalMilliseconds;
        double meshesMs = System.Diagnostics.Stopwatch.GetElapsedTime(generated, end).TotalMilliseconds;
        Log.Info("world", $"generated world: {Biome} seed={seed} over {Chapter}, {ChunksPerSide}x{ChunksPerSide} chunks of {ChunkMetres:0} m at {MeshMetres:0} m, markers kept={kept} partition entries dropped={dropped}, heights ms={heightsMs:0} meshes ms={meshesMs:0}");
        return gamez;
    }

    /// <summary>The ground a quad is painted with. Rock where it is steep, scrub on the mesa tops
    /// and in the washes, sand on the basin floor.</summary>
    internal static Ground PickGround(float slope, float height, float wash) =>
        slope > CliffSlope ? Ground.Rock
        : height > DesertTerrain.BasinHeight + MesaTopRise || wash > WashScrub ? Ground.Scrub
        : Ground.Sand;

    // The ground of mesh quad (qx, qz), counted from the grid's low x, low z corner. Read off the
    // heightfield, so a quad in the next chunk answers the same.
    private static Ground GroundOf(DesertTerrain t, int qx, int qz)
    {
        int stride = (int)(MeshMetres / HeightSpacing);
        int i = qx * stride, j = qz * stride;
        float a = t.At(i, j), b = t.At(i + stride, j), c = t.At(i, j + stride), d = t.At(i + stride, j + stride);
        float lo = MathF.Min(MathF.Min(a, b), MathF.Min(c, d));
        float hi = MathF.Max(MathF.Max(a, b), MathF.Max(c, d));
        float wash = (t.WashAt(i, j) + t.WashAt(i + stride, j) + t.WashAt(i, j + stride) + t.WashAt(i + stride, j + stride)) / 4f;
        return PickGround((hi - lo) / MeshMetres, (a + b + c + d) / 4f, wash);
    }

    // The overlay a quad of `ground` takes toward a `next` neighbour, as C2 draws its edges. Scrub
    // fringes sand, rock fringes either; -1 for none.
    private static int EdgeMaterial(Ground ground, Ground next, Palette p) =>
        next == Ground.Rock && ground != Ground.Rock ? p.RockEdge
        : next == Ground.Scrub && ground == Ground.Sand ? p.ScrubEdge
        : -1;

    private static GameZMesh BuildChunk(DesertTerrain t, int col, int row, Palette palette)
    {
        int quads = (int)(ChunkMetres / MeshMetres);
        int stride = (int)(MeshMetres / HeightSpacing);
        int side = quads + 1;
        // Grid index of the chunk's low-x, low-z corner. Row 0 is the high z edge.
        int i0 = col * quads * stride;
        int j0 = (ChunksPerSide - 1 - row) * quads * stride;
        float half = t.HalfExtent;

        var mesh = new GameZMesh();
        for (int b = 0; b < side; b++)
        {
            for (int a = 0; a < side; a++)
            {
                int i = i0 + (a * stride);
                int j = j0 + (b * stride);
                mesh.Vertices.Add(new Vector3(Centre.X + (i * t.Spacing) - half, t.At(i, j), Centre.Y + (j * t.Spacing) - half));
                float dx = (t.At(i + stride, j) - t.At(i - stride, j)) / (2f * MeshMetres);
                float dz = (t.At(i, j + stride) - t.At(i, j - stride)) / (2f * MeshMetres);
                mesh.Normals.Add(new Vector3(-dx, 1f, -dz).Normalized());
            }
        }

        for (int b = 0; b < quads; b++)
        {
            for (int a = 0; a < quads; a++)
            {
                // Corners (x0,z0), (x0,z1), (x1,z1), (x1,z0): the winding C2's own ground faces up by.
                int[] corners = { (b * side) + a, ((b + 1) * side) + a, ((b + 1) * side) + a + 1, (b * side) + a + 1 };
                int qx = (i0 / stride) + a, qz = (j0 / stride) + b;
                var ground = GroundOf(t, qx, qz);
                int material = ground switch { Ground.Rock => palette.Rock, Ground.Scrub => palette.Scrub, _ => palette.Sand };
                bool rock = ground == Ground.Rock;
                var poly = new GameZPolygon
                {
                    MaterialIndex = material,
                    UvCoords = new List<Vector2>(4),
                    VertexColors = new List<Color>(4),
                    NormalIndices = new List<int>(corners),
                };
                // Rock is mapped along the face's own level line, so the strata stand rather than smear.
                var faceN = mesh.Normals[corners[0]] + mesh.Normals[corners[1]] + mesh.Normals[corners[2]] + mesh.Normals[corners[3]];
                var along = new Vector2(-faceN.Z, faceN.X);
                along = along.LengthSquared() > 1e-6f ? along.Normalized() : Vector2.Right;
                foreach (int c in corners)
                {
                    var v = mesh.Vertices[c];
                    poly.VertexIndices.Add(c);
                    poly.UvCoords.Add(rock
                        ? new Vector2(((v.X * along.X) + (v.Z * along.Y)) / MetresPerRepeat, v.Y / CliffMetresPerRepeat)
                        : new Vector2((v.X / MetresPerRepeat) + UvOffset.X, (v.Z / MetresPerRepeat) + UvOffset.Y));
                    float shade = Math.Clamp(mesh.Normals[c].Dot(SunDir) / SunDir.Y, 0f, 1f);
                    float g = ShadeFloor + ((1f - ShadeFloor) * shade);
                    poly.VertexColors.Add(new Color(g, g, g));
                }
                AddEdges(poly, mesh, corners, t, qx, qz, ground, palette);
                mesh.Polygons.Add(poly);
            }
        }

        return mesh;
    }

    // One overlay pass per side whose neighbour fringes into this quad. `toward` runs 0..1 across
    // the quad to that side; the fringe fades along it.
    private static void AddEdges(GameZPolygon poly, GameZMesh mesh, int[] corners, DesertTerrain t,
        int qx, int qz, Ground ground, Palette palette)
    {
        int last = (ChunksPerSide * (int)(ChunkMetres / MeshMetres)) - 1;
        var x0z0 = mesh.Vertices[corners[0]];
        foreach (var (dx, dz) in Sides)
        {
            int nx = qx + dx, nz = qz + dz;
            if (nx < 0 || nz < 0 || nx > last || nz > last)
            {
                continue;
            }
            var next = GroundOf(t, nx, nz);
            int edge = EdgeMaterial(ground, next, palette);
            if (edge < 0)
            {
                continue;
            }
            var uv = new List<Vector2>(4);
            foreach (int c in corners)
            {
                var v = mesh.Vertices[c];
                float fx = (v.X - x0z0.X) / MeshMetres, fz = (v.Z - x0z0.Z) / MeshMetres;
                float toward = dx > 0 ? fx : dx < 0 ? 1f - fx : dz > 0 ? fz : 1f - fz;
                float run = (dx != 0 ? v.Z : v.X) / MetresPerRepeat;
                // The scrub fringe is opaque along its bottom row (v = 1), the rock's along its left (u = 0).
                uv.Add(next == Ground.Rock ? new Vector2(1f - toward, run) : new Vector2(run, toward));
            }
            (poly.OverlayPasses ??= new List<GameZPolygonPass>()).Add(new GameZPolygonPass { MaterialIndex = edge, UvCoords = uv });
        }
    }

    private static bool HasGeometry(GameZ gamez, int idx)
    {
        if (idx < 0 || idx >= gamez.Nodes.Count)
        {
            return false;
        }
        var stack = new Stack<int>();
        stack.Push(idx);
        while (stack.Count > 0)
        {
            var n = gamez.Nodes[stack.Pop()];
            if (n.MeshIndex >= 0 && n.MeshIndex < gamez.Meshes.Count && gamez.Meshes[n.MeshIndex].Polygons.Count > 0)
            {
                return true;
            }
            foreach (int c in n.Children)
            {
                stack.Push(c);
            }
        }
        return false;
    }

    // The material the chapter's own polygons paint a texture with most. The chunks then take its
    // surface type (soil) and the clutter templates keyed by that texture.
    private static int MostUsedMaterial(GameZ gamez, string texture)
    {
        var counts = new Dictionary<int, int>();
        foreach (var mesh in gamez.Meshes)
        {
            foreach (var p in mesh.Polygons)
            {
                Count(p.MaterialIndex);
                foreach (var pass in p.OverlayPasses ?? new List<GameZPolygonPass>())
                {
                    Count(pass.MaterialIndex);
                }
            }
        }
        void Count(int m)
        {
            if (m >= 0 && m < gamez.Materials.Count && gamez.Materials[m].TextureName is { } name
                && name.StartsWith(texture + ".", StringComparison.OrdinalIgnoreCase))
            {
                counts[m] = counts.GetValueOrDefault(m) + 1;
            }
        }

        int best = -1, most = 0;
        foreach (var (m, c) in counts)
        {
            if (c > most)
            {
                best = m;
                most = c;
            }
        }
        return best;
    }

    // C2's materials the desert paints with; an edge of -1 is a fringe the chapter lacks, left out.
    private readonly record struct Palette(int Sand, int Scrub, int Rock, int ScrubEdge, int RockEdge);
}
