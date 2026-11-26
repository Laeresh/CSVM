using System;

namespace CSVM.Mech3;

/// <summary>
/// The generated desert-mesa heightfield: flat basins cut by steep-sided mesas and arroyos, from a
/// seed. A square grid of heights in metres, centred on the world origin, that the generated stage
/// meshes into chunks. Pure arithmetic on a hash noise, so a seed gives the same ground on every
/// machine and the grid is never saved.
/// </summary>
public sealed class DesertTerrain
{
    /// <summary>The basin floor's mean height, metres. The original worlds' terrain sits at y 100
    /// to 160, so the chapter's fog and cloud deck stay where they were authored.</summary>
    public const float BasinHeight = 120f;

    /// <summary>How far a mesa top stands above the basin, metres, before its seed jitter.</summary>
    public const float MesaRise = 150f;

    /// <summary>How deep an arroyo cuts below the basin floor, metres.</summary>
    public const float ArroyoDepth = 25f;

    /// <summary>The basin floor's relief either side of <see cref="BasinHeight"/>, metres.</summary>
    public const float BasinRelief = 30f;

    private const float MesaWavelength = 2200f;
    private const float ArroyoWavelength = 1800f;
    private const float ArroyoWidth = 0.12f;
    private const float BasinWavelength = 2500f;

    // The mesa mask's threshold band: below the low edge is basin, above the high edge is mesa
    // top. A narrow band is what makes the sides steep.
    private const float MesaEdgeLow = 0.58f;
    private const float MesaEdgeHigh = 0.63f;

    // Thermal erosion: material moves downhill wherever a step is steeper than the talus slope.
    // Cliffs above it are kept steep but lose their one-cell stair; a few passes is "light".
    private const int ErosionPasses = 6;
    private const float TalusSlope = 1.6f;
    private const float ErosionRate = 0.25f;

    private readonly float[] _h;
    private readonly float[] _wash;

    private DesertTerrain(int seed, float halfExtent, float spacing)
    {
        Seed = seed;
        HalfExtent = halfExtent;
        Spacing = spacing;
        Samples = (int)MathF.Round(halfExtent * 2f / spacing) + 1;
        _h = new float[Samples * Samples];
        _wash = new float[Samples * Samples];
    }

    public int Seed { get; }

    /// <summary>Half the grid's side, metres.</summary>
    public float HalfExtent { get; }

    /// <summary>Metres between neighbouring samples.</summary>
    public float Spacing { get; }

    /// <summary>Samples along one side of the grid.</summary>
    public int Samples { get; }

    /// <summary>Builds the heightfield for <paramref name="seed"/>.</summary>
    public static DesertTerrain Generate(int seed, float halfExtent = 8000f, float spacing = 25f)
    {
        var t = new DesertTerrain(seed, halfExtent, spacing);
        // Each feature reads its own noise channel, so changing one never reshapes the others.
        for (int j = 0; j < t.Samples; j++)
        {
            for (int i = 0; i < t.Samples; i++)
            {
                float x = (i * spacing) - halfExtent;
                float z = (j * spacing) - halfExtent;
                t._h[(j * t.Samples) + i] = t.Shape(x, z, out t._wash[(j * t.Samples) + i]);
            }
        }
        t.Erode();
        return t;
    }

    /// <summary>The sample at grid index (<paramref name="i"/>, <paramref name="j"/>), clamped to
    /// the grid's edge.</summary>
    public float At(int i, int j)
    {
        i = Math.Clamp(i, 0, Samples - 1);
        j = Math.Clamp(j, 0, Samples - 1);
        return _h[(j * Samples) + i];
    }

    /// <summary>How far into an arroyo the sample at (<paramref name="i"/>, <paramref name="j"/>)
    /// lies: 0 off any wash, 1 on its bed. Clamped to the grid's edge.</summary>
    public float WashAt(int i, int j)
    {
        i = Math.Clamp(i, 0, Samples - 1);
        j = Math.Clamp(j, 0, Samples - 1);
        return _wash[(j * Samples) + i];
    }

    /// <summary>The ground's height at world (<paramref name="x"/>, <paramref name="z"/>), bilinear
    /// between samples; past the edge it holds the edge's height.</summary>
    public float HeightAt(float x, float z)
    {
        float fx = Math.Clamp((x + HalfExtent) / Spacing, 0f, Samples - 1);
        float fz = Math.Clamp((z + HalfExtent) / Spacing, 0f, Samples - 1);
        int i = Math.Min((int)fx, Samples - 2);
        int j = Math.Min((int)fz, Samples - 2);
        float u = fx - i;
        float v = fz - j;
        float a = Lerp(At(i, j), At(i + 1, j), u);
        float b = Lerp(At(i, j + 1), At(i + 1, j + 1), u);
        return Lerp(a, b, v);
    }

    /// <summary>The slope at grid index (<paramref name="i"/>, <paramref name="j"/>) as rise over
    /// run, from central differences. 0 is flat, 1 is 45 degrees.</summary>
    public float SlopeAt(int i, int j)
    {
        float dx = (At(i + 1, j) - At(i - 1, j)) / (2f * Spacing);
        float dz = (At(i, j + 1) - At(i, j - 1)) / (2f * Spacing);
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }

    private static float Fade(float t) => t * t * (3f - (2f * t));

    private static float Lerp(float a, float b, float t) => a + ((b - a) * t);

    private static float SmoothStep(float lo, float hi, float x) => Fade(Math.Clamp((x - lo) / (hi - lo), 0f, 1f));

    private float Shape(float x, float z, out float wash)
    {
        // Fbm sits near 0.5 with a spread of about a quarter, so this spans about the relief.
        float basin = (Fbm(x / BasinWavelength, z / BasinWavelength, 0, 5) - 0.5f) * 4f * BasinRelief;

        // Mesa: a smooth mask thresholded into plateaus, with a second tier on the tallest.
        float m = Fbm(x / MesaWavelength, z / MesaWavelength, 1, 4);
        float mesa = SmoothStep(MesaEdgeLow, MesaEdgeHigh, m);
        float tier = SmoothStep(MesaEdgeHigh + 0.07f, MesaEdgeHigh + 0.09f, m);
        float rise = MesaRise * (0.75f + (0.5f * Fbm(x / 6000f, z / 6000f, 2, 2)));
        float plateau = (mesa * rise) + (tier * rise * 0.35f);

        // Arroyos: where a ridged channel's noise crosses zero, only out on the basin floor.
        float r = MathF.Abs((Fbm(x / ArroyoWavelength, z / ArroyoWavelength, 3, 3) * 2f) - 1f);
        float channel = 1f - SmoothStep(0f, ArroyoWidth, r);
        wash = channel * (1f - mesa);

        return BasinHeight + basin + plateau - (wash * ArroyoDepth);
    }

    private void Erode()
    {
        int n = Samples;
        var delta = new float[_h.Length];
        float maxStep = TalusSlope * Spacing;
        int[] neighbours = { -1, 1, -n, n };
        for (int pass = 0; pass < ErosionPasses; pass++)
        {
            Array.Clear(delta);
            for (int j = 1; j < n - 1; j++)
            {
                for (int i = 1; i < n - 1; i++)
                {
                    int c = (j * n) + i;
                    // Move toward the lowest of the four neighbours only, which keeps it cheap
                    // and conserves material exactly.
                    int low = c;
                    float lowH = _h[c];
                    foreach (int offset in neighbours)
                    {
                        int k = c + offset;
                        if (_h[k] < lowH)
                        {
                            lowH = _h[k];
                            low = k;
                        }
                    }
                    float step = _h[c] - lowH;
                    if (low != c && step > maxStep)
                    {
                        float move = (step - maxStep) * 0.5f * ErosionRate;
                        delta[c] -= move;
                        delta[low] += move;
                    }
                }
            }
            for (int k = 0; k < _h.Length; k++)
            {
                _h[k] += delta[k];
            }
        }
    }

    // Fractal sum of value noise, 0..1, each octave half the wavelength and half the weight.
    private float Fbm(float x, float z, int channel, int octaves)
    {
        float sum = 0f;
        float weight = 0.5f;
        float total = 0f;
        for (int o = 0; o < octaves; o++)
        {
            sum += ValueNoise(x, z, (channel * 16) + o) * weight;
            total += weight;
            x *= 2f;
            z *= 2f;
            weight *= 0.5f;
        }
        return sum / total;
    }

    private float ValueNoise(float x, float z, int layer)
    {
        int xi = (int)MathF.Floor(x);
        int zi = (int)MathF.Floor(z);
        float u = Fade(x - xi);
        float v = Fade(z - zi);
        float a = Lerp(Hash(xi, zi, layer), Hash(xi + 1, zi, layer), u);
        float b = Lerp(Hash(xi, zi + 1, layer), Hash(xi + 1, zi + 1, layer), u);
        return Lerp(a, b, v);
    }

    // 0..1 from a lattice point, the seed and the layer. Integer mixing only, so it is the same
    // value on every platform.
    private float Hash(int x, int z, int layer)
    {
        unchecked
        {
            uint h = (uint)Seed * 0x9E3779B1u;
            h ^= (uint)x * 0x85EBCA6Bu;
            h = (h << 13) | (h >> 19);
            h ^= (uint)z * 0xC2B2AE35u;
            h = (h << 17) | (h >> 15);
            h ^= (uint)layer * 0x27D4EB2Fu;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }
}
