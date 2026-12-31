using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// Stones on a generated world under Rich: our own low-poly rocks, built in code on the biome's rock
/// material, at the profile's rates and sizes. They take the ground's texture, normal map, light and fog. Scree crowds the quads beside rock,
/// rock carries some, and open ground carries few, scaled by the density noise and none on bare ground.
/// Never solid. Drawn per partition cell under the clutter fade, and copied past the map edge.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedStones.cs.
/// </summary>
public sealed class GeneratedStones
{
    /// <summary>The name of a map-edge cell's stone node.</summary>
    public const string CopyName = "stones";

    /// <summary>The stone shapes, each one gamez mesh.</summary>
    public const int Variants = 4;

    // A stone sinks this share of its size per unit of slope tangent, so its uphill side never floats.
    private const float SinkPerSlope = 0.5f;

    // Metres of rock texture one repeat spans on a stone, so a stone shows a patch of the rock's grain.
    private const float UvMetres = 4f;

    // How far stones draw where the clutter never fades, metres.
    private const float NeverFadesM = 1000f;

    // TUNE. The clutter fade band in authored metres, which the View Distance scales as every stamp's.
    private static readonly Vector2 FadeMin = new(90f, 130f), FadeMax = new(120f, 170f);

    private readonly Func<int, ArrayMesh?> _mesh;
    private readonly GeneratedWorld.Grid _grid;
    private readonly int[] _meshes;
    private readonly ArrayMesh?[] _drawn = new ArrayMesh?[Variants];
    private readonly List<(MultiMeshInstance3D Node, float Radius)> _cells = new();
    private readonly Dictionary<Rect2, List<Stone>> _areas = new();
    private List<Stone> _stones = new();
    private bool _built;

    private GeneratedStones(Func<int, ArrayMesh?> mesh, GeneratedWorld.Grid grid, int[] meshes)
    {
        _mesh = mesh;
        _grid = grid;
        _meshes = meshes;
    }

    /// <summary>The node drawing the stones over the map, hidden while Rich is off.</summary>
    public Node3D Root { get; } = new() { Name = "generated_stones", Visible = false };

    /// <summary>Every stone placed, empty until the first <see cref="Follow"/> with Rich on.</summary>
    public IReadOnlyList<Stone> Stones => _stones;

    /// <summary>The stones over a generated world, null over a chapter's own world or one built with no stone meshes.</summary>
    /// <param name="mesh">The drawn mesh of a gamez mesh index, faded as clutter is.</param>
    public static GeneratedStones? Create(GameZ gamez, Func<int, ArrayMesh?> mesh) =>
        gamez.Generated() is { StoneMeshes.Count: Variants } grid ? new GeneratedStones(mesh, grid, grid.StoneMeshes.ToArray()) : null;

    /// <summary>Adds the stone shapes to <paramref name="gamez"/> on <paramref name="material"/>, the biome's rock,
    /// and returns their mesh indices. No node draws them; <see cref="Follow"/> instances them.</summary>
    public static int[] AddMeshes(GameZ gamez, int material)
    {
        var indices = new int[Variants];
        for (int v = 0; v < Variants; v++)
        {
            gamez.Meshes.Add(Shape(v, material));
            indices[v] = gamez.Meshes.Count - 1;
        }

        return indices;
    }

    /// <summary>Shows the stones exactly while <see cref="VegetationQualitySetting.RichOn"/>, placing and building them
    /// the first time, and ranges their cells at the standing clutter fade scale.</summary>
    public void Follow()
    {
        bool on = VegetationQualitySetting.RichOn;
        if (on && !_built)
            Build();
        Root.Visible = on;
        foreach (var (node, radius) in _cells)
            node.VisibilityRangeEnd = RangeEnd(radius);
    }

    /// <summary>The stones standing in <paramref name="source"/>, drawn moved by <paramref name="mirror"/>, for the map
    /// edge; null where none stands or before the first build.</summary>
    public Node3D? Copy(Rect2 source, Transform3D mirror)
    {
        if (!_built)
            return null;
        if (!_areas.TryGetValue(source, out var list))
            _areas[source] = list = _stones.Where(s => source.HasPoint(new Vector2(s.At.X, s.At.Z))).ToList();
        if (list.Count == 0)
            return null;
        var copy = new Node3D { Name = CopyName, Transform = mirror };
        foreach (var node in Draw(list))
            copy.AddChild(node.Node);
        return copy;
    }

    /// <summary>Stones a hectare on one 64 m quad at the biome's <paramref name="t"/>: none past its
    /// <see cref="BiomeProfile.StoneTune.MaxSlope"/>, else rock's or scree's own rate.
    /// Open ground takes its rate times <paramref name="density"/>, the density noise's factor (0 bare, 2 densest). The sea, paving and beach take none.</summary>
    internal static float PerHectare(BiomeProfile.StoneTune t, GeneratedWorld.Ground ground, bool scree, float slope, float density) =>
        slope > t.MaxSlope || ground is GeneratedWorld.Ground.Water or GeneratedWorld.Ground.Paved or GeneratedWorld.Ground.Beach ? 0f
        : ground == GeneratedWorld.Ground.Rock ? t.RockPerHa
        : scree ? t.ScreePerHa
        : (ground == GeneratedWorld.Ground.Scrub ? t.ScrubPerHa : t.SandPerHa) * density;

    /// <summary>Every stone on <paramref name="grid"/>, a function of the seed and the quad alone, so a cell's stones
    /// never depend on another's.</summary>
    internal static List<Stone> Place(GeneratedWorld.Grid grid)
    {
        float m = GeneratedWorld.MeshMetres;
        var t = grid.Profile.Stones;
        // Beside a rock face the scree is its talus: its own rate, thinning down the slope from the face's foot.
        var face = grid.Face is { Tune.TalusPerHa: > 0f } f ? f : null;
        int stride = (int)(m / grid.Spacing);
        float x0 = grid.Centre.X - grid.HalfExtent, z0 = grid.Centre.Y - grid.HalfExtent;
        // Each row of quads is placed on its own, then joined in row order.
        var rows = new List<Stone>[grid.Quads];
        System.Threading.Tasks.Parallel.For(0, grid.Quads, qz =>
        {
            var stones = rows[qz] = new List<Stone>();
            for (int qx = 0; qx < grid.Quads; qx++)
            {
                var ground = grid.GroundAt(qx, qz);
                float h00 = grid.At(qx * stride, qz * stride), h10 = grid.At((qx + 1) * stride, qz * stride);
                float h01 = grid.At(qx * stride, (qz + 1) * stride), h11 = grid.At((qx + 1) * stride, (qz + 1) * stride);
                float slope = new Vector2(h10 + h11 - h00 - h01, h01 + h11 - h00 - h10).Length() / (2f * m);
                bool scree = ground != GeneratedWorld.Ground.Rock && RockBeside(grid, qx, qz);
                // A worked field is cleared of stones.
                float rate = grid.FieldAt(qx, qz) != GeneratedWorld.Field.None || grid.YardAt(qx, qz) ? 0f : PerHectare(t, ground, scree, slope, grid.Density(x0 + ((qx + 0.5f) * m), z0 + ((qz + 0.5f) * m)));
                bool talus = face != null && scree && rate > 0f;
                rate = talus ? face!.Tune.TalusPerHa : rate;
                float expected = rate * m * m / 10000f;
                int n = (int)expected + (Unit(grid.Seed, qx, qz, -1) < expected - (int)expected ? 1 : 0);
                for (int i = 0; i < n; i++)
                {
                    // Kept off the quad's edges, where float rounding would put a stone in its neighbour.
                    float x = x0 + ((qx + 0.01f + (0.98f * Unit(grid.Seed, qx, qz, (i * 5) + 0))) * m);
                    float z = z0 + ((qz + 0.01f + (0.98f * Unit(grid.Seed, qx, qz, (i * 5) + 1))) * m);
                    // A rock or shore quad dips under the sea. No stone stands in the water or at its edge, on a line's bed, on a yard or in a
                    // coal town's house. None stands on a heap's waste either, which reaches past the heap's yarded quads.
                    if (grid.HeightAt(x, z) < GeneratedWorld.DryAbove || (grid.Lines?.OnBed(x, z) ?? false) || grid.PlotAt(x, z) is { Crop: GeneratedFarms.Crop.Yard or GeneratedFarms.Crop.Dirt }
                        || grid.CoalTowns.Any(c => c.Bounds.HasPoint(new Vector2(x, z)) && c.Distance(new Vector2(x, z)) <= 0f)
                        || (grid.RingsOn(qx, qz)?.Any(h => h.Ring(new Vector2(x, z)) > 0f) ?? false))
                        continue;
                    if (talus && Unit(grid.Seed, qx, qz, -2 - i) >= face!.TalusShare(x, z))
                        continue;
                    float u = Unit(grid.Seed, qx, qz, (i * 5) + 2);
                    float size = scree ? Mathf.Lerp(t.ScreeMinM, t.ScreeMaxM, u * u) : Mathf.Lerp(t.OpenMinM, t.OpenMaxM, u * u * u);
                    var at = new Vector3(x, grid.HeightAt(x, z) - (size * SinkPerSlope * slope), z);
                    float yaw = Unit(grid.Seed, qx, qz, (i * 5) + 3) * Mathf.Tau;
                    int variant = Math.Min((int)(Unit(grid.Seed, qx, qz, (i * 5) + 4) * Variants), Variants - 1);
                    stones.Add(new Stone(at, yaw, size, variant, scree));
                }
            }
        });

        return rows.SelectMany(r => r).ToList();
    }

    private static bool RockBeside(GeneratedWorld.Grid grid, int qx, int qz)
    {
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (grid.GroundAt(qx + dx, qz + dz) == GeneratedWorld.Ground.Rock)
                    return true;
            }
        }

        return false;
    }

    // 0..1 from the seed, a quad and a draw: integer mixing, the same on every machine.
    private static float Unit(int seed, int qx, int qz, int draw)
    {
        unchecked
        {
            uint h = ((uint)seed * 0x9E3779B1u) ^ ((uint)qx * 0x85EBCA6Bu) ^ ((uint)qz * 0xC2B2AE35u) ^ ((uint)draw * 0x27D4EB2Fu);
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

    // One stone shape: an icosahedron pushed in and out per corner and squashed, faceted, a quarter of it below its
    // origin, about a metre across. Each face is rock-textured by its dominant axis and takes a little tone of its own.
    private static GameZMesh Shape(int variant, int material)
    {
        float phi = (1f + MathF.Sqrt(5f)) / 2f;
        var corners = new List<Vector3>();
        foreach (float a in new[] { -1f, 1f })
        {
            foreach (float b in new[] { -phi, phi })
            {
                corners.Add(new Vector3(a, b, 0f));
                corners.Add(new Vector3(0f, a, b));
                corners.Add(new Vector3(b, 0f, a));
            }
        }
        var squash = new Vector3(1f, 0.5f + (0.25f * Unit(variant, 0, 0, 100)), 0.75f + (0.3f * Unit(variant, 0, 0, 101)));
        var mesh = new GameZMesh();
        for (int i = 0; i < corners.Count; i++)
            mesh.Vertices.Add(corners[i].Normalized() * (0.7f + (0.5f * Unit(variant, 0, 0, i))) * squash * 0.5f);
        float low = mesh.Vertices.Min(p => p.Y), high = mesh.Vertices.Max(p => p.Y);
        for (int i = 0; i < mesh.Vertices.Count; i++)
            mesh.Vertices[i] -= new Vector3(0f, low + (0.25f * (high - low)), 0f);

        // The faces are the corner triples two units apart pairwise, the icosahedron's edge.
        for (int i = 0; i < corners.Count; i++)
        {
            for (int j = i + 1; j < corners.Count; j++)
            {
                for (int k = j + 1; k < corners.Count; k++)
                {
                    if (!Edge(corners[i], corners[j]) || !Edge(corners[j], corners[k]) || !Edge(corners[i], corners[k]))
                        continue;
                    // Outward by the original's winding: (b - a) x (c - a) points away from the middle.
                    var (a, b, c) = (mesh.Vertices[i], mesh.Vertices[j], mesh.Vertices[k]);
                    int[] face = (b - a).Cross(c - a).Dot(a + b + c) > 0f ? new[] { i, j, k } : new[] { i, k, j };
                    AddFace(mesh, face, material, Unit(variant, i, j, k));
                }
            }
        }

        return mesh;

        bool Edge(Vector3 p, Vector3 q) => MathF.Abs(p.DistanceTo(q) - 2f) < 1e-3f;
    }

    private static void AddFace(GameZMesh mesh, int[] face, int material, float tone)
    {
        var (a, b, c) = (mesh.Vertices[face[0]], mesh.Vertices[face[1]], mesh.Vertices[face[2]]);
        var normal = (b - a).Cross(c - a).Normalized();
        mesh.Normals.Add(normal);
        int n = mesh.Normals.Count - 1;
        var axis = normal.Abs();
        float g = 0.6f + (0.2f * tone);
        var poly = new GameZPolygon
        {
            MaterialIndex = material,
            UvCoords = new List<Vector2>(3),
            VertexColors = new List<Color>(3),
            NormalIndices = new List<int> { n, n, n },
        };
        foreach (int v in face)
        {
            var p = mesh.Vertices[v];
            poly.VertexIndices.Add(v);
            poly.UvCoords.Add((axis.Y >= axis.X && axis.Y >= axis.Z ? new Vector2(p.X, p.Z) : axis.X >= axis.Z ? new Vector2(p.Z, p.Y) : new Vector2(p.X, p.Y)) / UvMetres);
            poly.VertexColors.Add(new Color(g, g * 0.98f, g * 0.95f));
        }
        mesh.Polygons.Add(poly);
    }

    // The cell's range past its bounds at the standing fade scale, or a fixed reach where the clutter never fades.
    private static float RangeEnd(float radius)
    {
        float end = EffectsLevel.RangeEnd(true, false, FadeMax.Y * FadeMax.Y, radius, EffectsLevel.RegisteredScaleSq);
        return end > 0f ? end : NeverFadesM + radius;
    }

    // Places the stones and draws them, one MultiMesh per partition cell and shape.
    private void Build()
    {
        _built = true;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        _stones = Place(_grid);
        long placed = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int v = 0; v < Variants; v++)
            _drawn[v] = _mesh(_meshes[v]);
        float cell = GeneratedWorld.ChunkMetres;
        float x0 = _grid.Centre.X - _grid.HalfExtent, z0 = _grid.Centre.Y - _grid.HalfExtent;
        foreach (var group in _stones.GroupBy(s => ((int)MathF.Floor((s.At.X - x0) / cell), (int)MathF.Floor((s.At.Z - z0) / cell))))
        {
            foreach (var drawn in Draw(group.ToList()))
            {
                Root.AddChild(drawn.Node);
                _cells.Add(drawn);
            }
        }
        int scree = _stones.Count(s => s.Scree);
        Log.Info("world", $"generated stones: {_stones.Count} placed ({scree} scree) in {_cells.Count} cell meshes, place ms={System.Diagnostics.Stopwatch.GetElapsedTime(start, placed).TotalMilliseconds:0} build ms={System.Diagnostics.Stopwatch.GetElapsedTime(placed).TotalMilliseconds:0}");
    }

    // One MultiMesh per shape over the stones, each relative to the node's position at the stones' bounds' middle.
    private IEnumerable<(MultiMeshInstance3D Node, float Radius)> Draw(List<Stone> stones)
    {
        for (int v = 0; v < Variants; v++)
        {
            if (_drawn[v] is not { } mesh)
                continue;
            var mine = stones.Where(s => s.Variant == v).ToList();
            if (mine.Count == 0)
                continue;
            var bounds = new Aabb(mine[0].At, Vector3.Zero);
            foreach (var s in mine)
                bounds = bounds.Expand(s.At);
            var centre = bounds.GetCenter();
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                Mesh = mesh,
                InstanceCount = mine.Count,
            };
            for (int i = 0; i < mine.Count; i++)
            {
                var s = mine[i];
                var basis = new Basis(Vector3.Up, s.Yaw).Scaled(new Vector3(s.Size, s.Size, s.Size));
                mm.SetInstanceTransform(i, new Transform3D(basis, s.At - centre));
                var fade = ClutterKindProps.FadeThresholds(FadeMin, FadeMax, Unit(_grid.Seed, i, v, 7));
                mm.SetInstanceCustomData(i, new Color(fade.X, fade.Y, fade.Z, 0f));
            }
            float radius = (bounds.Size * 0.5f).Length() + _grid.Profile.Stones.ScreeMaxM;
            var node = new MultiMeshInstance3D
            {
                Multimesh = mm,
                Position = centre,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Name = $"stones_{v}_{(int)centre.X}_{(int)centre.Z}",
                VisibilityRangeEnd = RangeEnd(radius),
            };
            yield return (node, radius);
        }
    }

    /// <summary>One stone: its foot, its turn about Y, its size across in metres, its shape, and whether it is scree.</summary>
    public readonly record struct Stone(Vector3 At, float Yaw, float Size, int Variant, bool Scree);
}
