using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Vegetation;

/// <summary>
/// Where forest mass is drawn under Rich, in square cells of <see cref="CellM"/> over the world node's area.
/// Each cell holds a canopy density from 0 to 1, the mean ground height under the canopy and the mean tree top.
/// Card forest bakes from the Rich stamps (<see cref="FromStamps"/>). Painted forest bakes from the ground
/// triangles picked as canopy (<see cref="FromPainted"/>). Cell 0 sits at the area's lowest X and Z, rows
/// along Z, as <see cref="VegetationMask"/>'s texels do. Original never bakes it; Mech3.md has the rules.
/// </summary>
public sealed class CanopyMask
{
    /// <summary>The cell edge in metres: three fir crowns across, 384 cells over a 12 km chapter.</summary>
    public const float CellM = 32f;

    /// <summary>The share of a cell under card crowns that counts as full forest. It is one fir crown (10 m
    /// across) per cell, the spacing C1's <c>terpat02</c> stamps its firs at.</summary>
    public const float FullCrownShare = 0.075f;

    /// <summary>The vegetation set a texture pick names to mark its ground as painted forest, as a
    /// <see cref="VegetationSet.Canopy"/> set does. Its members, if any, stamp among the crowns.</summary>
    public const string CanopySet = "canopy";

    // Samples along each cell side for the painted bake, 8 m apart.
    private const int PaintSamples = 4;

    private readonly float[] _density;
    private readonly float[] _ground;
    private readonly float[] _top;

    // A painted bake's sample heights per covered cell, PaintSamples squared row by row, NaN off the canopy.
    private readonly Dictionary<int, float[]> _samples = new();

    // A painted bake's triangles, and per cell the ones whose XZ shadow reaches it. A height blended from the samples
    // across a cliff stands a crown in the air, as at C3's Tiki Tunnel (#264).
    private readonly Dictionary<int, List<int>> _bins = new();
    private IReadOnlyList<Vector3> _painted = Array.Empty<Vector3>();

    // Brushed triangles follow the picked ones in _painted from this corner on, painted only where _brush rises.
    private int _brushedFrom = int.MaxValue;
    private VegetationMask? _brush;

    private CanopyMask(float left, float top, float right, float bottom)
    {
        MinX = Math.Min(left, right);
        MinZ = Math.Min(top, bottom);
        Width = Math.Max(1, (int)MathF.Ceiling((Math.Max(left, right) - MinX) / CellM));
        Height = Math.Max(1, (int)MathF.Ceiling((Math.Max(top, bottom) - MinZ) / CellM));
        _density = new float[Width * Height];
        _ground = new float[Width * Height];
        _top = new float[Width * Height];
    }

    /// <summary>Cells along X.</summary>
    public int Width { get; }

    /// <summary>Cells along Z.</summary>
    public int Height { get; }

    /// <summary>The world X and Z of cell 0's lowest corner.</summary>
    public float MinX { get; }

    public float MinZ { get; }

    /// <summary>Per cell, row by row: how much of the cell the canopy covers, 0 to 1.</summary>
    public IReadOnlyList<float> Density => _density;

    /// <summary>Per cell: the mean ground height under the canopy, 0 where the density is.</summary>
    public IReadOnlyList<float> Ground => _ground;

    /// <summary>Per cell: the mean tree-top height. Painted canopy has no trees, so it is the ground there.</summary>
    public IReadOnlyList<float> Top => _top;

    /// <summary>Bakes from card stamps. Each kept stamp's crown, a disc as wide as its card, is split bilinearly
    /// over the four cells around it. A regular stamp lattice then reads even, whatever its phase to the grid.
    /// Density is the crown share over <see cref="FullCrownShare"/>, held at 1; ground and top are crown-weighted
    /// means. A stamp with a zero basis is one the brush mask dropped, and counts nothing.</summary>
    public static CanopyMask FromStamps(IEnumerable<(Transform3D Placement, float Width, float Height)> stamps,
        float left, float top, float right, float bottom)
    {
        var mask = new CanopyMask(left, top, right, bottom);
        var crowns = new float[mask._density.Length];
        foreach (var (placement, width, height) in stamps)
        {
            var o = placement.Origin;
            if (mask.CellAt(o.X, o.Z) < 0 || placement.Basis.Y.LengthSquared() == 0f)
                continue;
            float crown = MathF.PI * width * width / 4f;
            float u = ((o.X - mask.MinX) / CellM) - 0.5f, v = ((o.Z - mask.MinZ) / CellM) - 0.5f;
            int i0 = (int)MathF.Floor(u), j0 = (int)MathF.Floor(v);
            for (int k = 0; k < 4; k++)
            {
                int i = i0 + (k & 1), j = j0 + (k >> 1);
                if (i < 0 || j < 0 || i >= mask.Width || j >= mask.Height)
                    continue;
                float w = crown * (1f - MathF.Abs(u - i)) * (1f - MathF.Abs(v - j));
                int c = (j * mask.Width) + i;
                crowns[c] += w;
                mask._ground[c] += w * o.Y;
                mask._top[c] += w * (o.Y + height);
            }
        }

        for (int c = 0; c < crowns.Length; c++)
        {
            if (crowns[c] <= 0f)
                continue;
            mask._density[c] = Math.Min(1f, crowns[c] / (FullCrownShare * CellM * CellM));
            mask._ground[c] /= crowns[c];
            mask._top[c] /= crowns[c];
        }

        return mask;
    }

    /// <summary>Bakes from ground triangles painted as canopy, three world corners each. A cell's density is the
    /// share of its sample points under one, less where <paramref name="brush"/> thins it. Ground and top
    /// are the mean height of the highest triangle over each covered point. A point under <paramref name="brushed"/>
    /// alone, the brush's ground, counts by the brush's rise over neutral there (<see cref="BrushRise"/>), none at neutral.</summary>
    public static CanopyMask FromPainted(IReadOnlyList<Vector3> triangles, float left, float top, float right, float bottom,
        VegetationMask? brush = null, IReadOnlyList<Vector3>? brushed = null)
    {
        var mask = new CanopyMask(left, top, right, bottom);
        int sw = mask.Width * PaintSamples, sh = mask.Height * PaintSamples;
        const float step = CellM / PaintSamples;
        var heights = new float[sw * sh];
        Array.Fill(heights, float.NaN);
        float[]? brushHeights = null;
        if (brush != null && brushed is { Count: > 0 })
        {
            mask._brush = brush;
            mask._brushedFrom = triangles.Count;
            mask._painted = triangles.Concat(brushed).ToArray();
            brushHeights = new float[sw * sh];
            Array.Fill(brushHeights, float.NaN);
            for (int t = 0; t + 2 < brushed.Count; t += 3)
                Fill(brushed[t], brushed[t + 1], brushed[t + 2], mask.MinX, mask.MinZ, step, sw, sh, brushHeights);
        }
        else
        {
            mask._painted = triangles;
        }
        for (int t = 0; t + 2 < triangles.Count; t += 3)
            Fill(triangles[t], triangles[t + 1], triangles[t + 2], mask.MinX, mask.MinZ, step, sw, sh, heights);
        for (int t = 0; t + 2 < mask._painted.Count; t += 3)
            mask.Bin(t);

        for (int j = 0; j < mask.Height; j++)
        {
            for (int i = 0; i < mask.Width; i++)
            {
                int covered = 0, picked = 0;
                float sum = 0f, brushedWeight = 0f;
                var samples = new float[PaintSamples * PaintSamples];
                for (int sj = 0; sj < PaintSamples; sj++)
                {
                    for (int si = 0; si < PaintSamples; si++)
                    {
                        int at = (((j * PaintSamples) + sj) * sw) + (i * PaintSamples) + si;
                        float y = heights[at];
                        if (!float.IsNaN(y))
                        {
                            picked++;
                        }
                        else if (brushHeights != null && !float.IsNaN(brushHeights[at])
                            && BrushRise(brush!, mask.MinX + (((i * PaintSamples) + si + 0.5f) * step), mask.MinZ + (((j * PaintSamples) + sj + 0.5f) * step)) is > 0f and var rise)
                        {
                            y = brushHeights[at];
                            brushedWeight += rise;
                        }
                        samples[(sj * PaintSamples) + si] = y;
                        if (float.IsNaN(y))
                            continue;
                        covered++;
                        sum += y;
                    }
                }

                if (covered == 0)
                    continue;
                int c = (j * mask.Width) + i;
                mask._samples[c] = samples;
                float thin = brush == null ? 1f : Math.Min(1f, brush.At(mask.MinX + ((i + 0.5f) * CellM), mask.MinZ + ((j + 0.5f) * CellM)));
                mask._density[c] = (thin * picked / (PaintSamples * PaintSamples)) + (brushedWeight / (PaintSamples * PaintSamples));
                mask._ground[c] = mask._top[c] = sum / covered;
            }
        }

        return mask;
    }

    /// <summary>Whether <paramref name="texture"/> is picked as painted canopy in <paramref name="entry"/>: to
    /// <see cref="CanopySet"/>, or to a set flagged <see cref="VegetationSet.Canopy"/>.</summary>
    public static bool IsCanopy(VegetationEntry entry, string texture) =>
        entry.SetFor(texture) is { } set && (set.Canopy || string.Equals(set.Name, CanopySet, StringComparison.OrdinalIgnoreCase));

    /// <summary>How much forest the brush paints on its own ground at a world X/Z: the mask's rise over neutral.
    /// It is 0 at neutral and nearly 1 at the densest paint, as <see cref="VegetationScatter.BrushKeeps"/> keeps.</summary>
    public static float BrushRise(VegetationMask brush, float x, float z) => Math.Clamp(brush.At(x, z) - 1f, 0f, 1f);

    /// <summary>The cell holding a world X/Z, -1 off the area.</summary>
    public int CellAt(float x, float z)
    {
        int i = (int)MathF.Floor((x - MinX) / CellM), j = (int)MathF.Floor((z - MinZ) / CellM);
        return i < 0 || j < 0 || i >= Width || j >= Height ? -1 : (j * Width) + i;
    }

    /// <summary>The painted surface's height at a world X/Z: the highest painted triangle over it, the layer the
    /// samples keep. Off the canopy, and on a stamp bake, the cell's mean ground; 0 off the area.</summary>
    public float SurfaceAt(float x, float z) =>
        PaintedAt(x, z) ?? (CellAt(x, z) is int c and >= 0 ? _ground[c] : 0f);

    /// <summary>The share of a cell's sample points a painted bake found on the canopy, 0 on a stamp bake.</summary>
    public float PaintedShare(int cell) =>
        _samples.TryGetValue(cell, out var s) ? (float)s.Count(y => !float.IsNaN(y)) / s.Length : 0f;

    /// <summary>Whether a painted triangle lies over a world X/Z; never on a stamp bake.</summary>
    public bool IsPainted(float x, float z) => PaintedAt(x, z) != null;

    // Marks every sample point in the triangle's XZ shadow with its height there, keeping the higher layer.
    private static void Fill(Vector3 a, Vector3 b, Vector3 c, float x0, float z0, float step, int sw, int sh, float[] heights)
    {
        float d = ((b.Z - c.Z) * (a.X - c.X)) + ((c.X - b.X) * (a.Z - c.Z));
        if (Math.Abs(d) < 1e-6f)
            return;
        int iMin = Math.Max(0, (int)MathF.Ceiling(((Math.Min(a.X, Math.Min(b.X, c.X)) - x0) / step) - 0.5f));
        int iMax = Math.Min(sw - 1, (int)MathF.Floor(((Math.Max(a.X, Math.Max(b.X, c.X)) - x0) / step) - 0.5f));
        int jMin = Math.Max(0, (int)MathF.Ceiling(((Math.Min(a.Z, Math.Min(b.Z, c.Z)) - z0) / step) - 0.5f));
        int jMax = Math.Min(sh - 1, (int)MathF.Floor(((Math.Max(a.Z, Math.Max(b.Z, c.Z)) - z0) / step) - 0.5f));
        for (int j = jMin; j <= jMax; j++)
        {
            float pz = z0 + ((j + 0.5f) * step);
            for (int i = iMin; i <= iMax; i++)
            {
                float px = x0 + ((i + 0.5f) * step);
                float w0 = (((b.Z - c.Z) * (px - c.X)) + ((c.X - b.X) * (pz - c.Z))) / d;
                float w1 = (((c.Z - a.Z) * (px - c.X)) + ((a.X - c.X) * (pz - c.Z))) / d;
                float w2 = 1f - w0 - w1;
                if (w0 < 0f || w1 < 0f || w2 < 0f)
                    continue;
                float y = (w0 * a.Y) + (w1 * b.Y) + (w2 * c.Y);
                ref float held = ref heights[(j * sw) + i];
                if (float.IsNaN(held) || y > held)
                    held = y;
            }
        }
    }

    // The highest painted triangle's height over a world X/Z, null where none is.
    private float? PaintedAt(float x, float z)
    {
        if (!_bins.TryGetValue(CellAt(x, z), out var list))
            return null;
        float? best = null;
        bool brushed = _brush != null && BrushRise(_brush, x, z) > 0f;
        foreach (int t in list)
        {
            if ((t < _brushedFrom || brushed) && VegetationGround.HeightIn(_painted[t], _painted[t + 1], _painted[t + 2], new Vector3(x, 0f, z)) is { } y && (best == null || y > best))
                best = y;
        }

        return best;
    }

    // Lists painted triangle t in every cell its XZ bounds reach.
    private void Bin(int t)
    {
        Vector3 a = _painted[t], b = _painted[t + 1], c = _painted[t + 2];
        int i0 = Math.Max(0, (int)MathF.Floor((Math.Min(a.X, Math.Min(b.X, c.X)) - MinX) / CellM));
        int i1 = Math.Min(Width - 1, (int)MathF.Floor((Math.Max(a.X, Math.Max(b.X, c.X)) - MinX) / CellM));
        int j0 = Math.Max(0, (int)MathF.Floor((Math.Min(a.Z, Math.Min(b.Z, c.Z)) - MinZ) / CellM));
        int j1 = Math.Min(Height - 1, (int)MathF.Floor((Math.Max(a.Z, Math.Max(b.Z, c.Z)) - MinZ) / CellM));
        for (int j = j0; j <= j1; j++)
        {
            for (int i = i0; i <= i1; i++)
            {
                if (!_bins.TryGetValue((j * Width) + i, out var list))
                    _bins[(j * Width) + i] = list = new List<int>();
                list.Add(t);
            }
        }
    }
}
