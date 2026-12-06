using System;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The rock faces (<see cref="RockFace"/>) on a solved appalachia world. The outline leaves the quad lines,
/// the talus lies below a face, and the forest keeps off the drawn rock. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class RockFaceTests
{
    private static readonly Lazy<GeneratedWorld.Grid> One = new(() => ParallelRidgesTests.Solve(1));

    /// <summary>Only appalachia draws rock faces; the other biomes carry the group inert.</summary>
    [Fact]
    public void OnlyTheRidgeAndValleyProfileDrawsFaces()
    {
        Assert.NotNull(One.Value.Face);
        foreach (var other in BiomeProfile.Known.Where(b => b != "appalachia").Select(BiomeProfile.Named))
        {
            var f = other!.RockFace;
            Assert.Equal((0f, 0f, string.Empty), (f.CutMetres, f.TalusPerHa, f.TalusTexture));
        }
    }

    /// <summary>The outline keeps within 4 m of a quad side between rock and other ground for under 1.5 quads at a stretch.
    /// So no edge follows the 64 m grid. The fray lines up with a side by chance for about a quad (66 m on seed 1).
    /// A straight run of the old edge field spans two (112 m).</summary>
    [Fact]
    public void TheOutlineLeavesTheQuadLines()
    {
        var g = One.Value;
        var face = g.Face!;
        var (run, x, z) = LongestRunOnTheQuads(g, face.Outer);
        Assert.True(run < 1.5f * GeneratedWorld.MeshMetres, $"the outline follows a quad side for {run} m, ending at {x:0},{z:0}");
    }

    /// <summary>Talus lies only below a face: from a point with talus the face is found up the fall line, higher.</summary>
    [Fact]
    public void TalusLiesBelowAFace()
    {
        var g = One.Value;
        var face = g.Face!;
        int found = 0;
        foreach (var (x, z) in NearRock(g))
        {
            float talus = face.Talus(x, z);
            if (talus >= 0f || talus <= -face.Tune.TalusMetres)
                continue;
            found++;
            var up = new Vector2(g.HeightAt(x + 4f, z) - g.HeightAt(x - 4f, z), g.HeightAt(x, z + 4f) - g.HeightAt(x, z - 4f)).Normalized();
            // The face is found between two reads 8 m apart, so the read after the talus's metres stands on it.
            var at = new Vector2(x, z) + (up * MathF.Ceiling(-talus / 8f) * 8f);
            Assert.True(face.Outer(at.X, at.Y) >= 0f, $"talus at {x:0},{z:0} finds no face {-talus:0} m up");
            Assert.True(g.HeightAt(at.X, at.Y) > g.HeightAt(x, z), $"talus at {x:0},{z:0} lies above its face");
        }
        Assert.True(found > 200, $"only {found} talus points were checked");
    }

    /// <summary>No tree stands on the rock a face draws, while some stand on its benches inside the outline.</summary>
    [Fact]
    public void TreesKeepOffTheDrawnRockAndHoldTheBenches()
    {
        var g = One.Value;
        var face = g.Face!;
        var cover = ForestCover.Of(g)!;
        float m = GeneratedWorld.MeshMetres, x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        int inside = 0;
        for (int qz = 0; qz < g.Quads; qz++)
        {
            for (int qx = 0; qx < g.Quads; qx++)
            {
                if (g.GroundAt(qx, qz) != GeneratedWorld.Ground.Rock)
                    continue;
                foreach (var (_, _, t) in cover.TreesIn(x0 + (qx * m), z0 + (qz * m), m))
                {
                    Assert.False(face.RockAt(t.At.X, t.At.Z), $"a tree at {t.At.X:0},{t.At.Z:0} stands on drawn rock");
                    inside += face.Outer(t.At.X, t.At.Z) >= 0f ? 1 : 0;
                }
            }
        }
        Assert.True(inside > 50, $"only {inside} trees stand on the faces' benches");
    }

    /// <summary>The ledges' map stretches no rock quad's ground by much more than a factor of 2 either way, on a quad's
    /// own heading (<see cref="RockFace.Fall"/>). Seed 1's worst is 2.13, a triangle falling past 45 degrees off it.</summary>
    [Fact]
    public void TheLedgeMapStretchesRockAboutTwiceAtMost()
    {
        var g = One.Value;
        var face = g.Face!;
        float m = GeneratedWorld.MeshMetres, x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent, worst = 1f;
        int quads = 0;
        for (int qz = 0; qz < g.Quads; qz++)
        {
            for (int qx = 0; qx < g.Quads; qx++)
            {
                // A portal's cutting slices its flank steeper than any ledge, so quads near a face are not the ledges' to judge.
                var mid = new Vector2(x0 + ((qx + 0.5f) * m), z0 + ((qz + 0.5f) * m));
                if (g.GroundAt(qx, qz) != GeneratedWorld.Ground.Rock || (g.Lines?.Rail?.Faces.Any(f => f.At.DistanceTo(mid) < 200f) ?? false))
                    continue;
                quads++;
                var fall = face.Fall(qx, qz);
                Vector3 P(float a, float b) => new(x0 + ((qx + a) * m), g.HeightAt(x0 + ((qx + a) * m), z0 + ((qz + b) * m)), z0 + ((qz + b) * m));
                worst = Math.Max(worst, Stretch(face, fall, P(0, 0), P(1, 0), P(0, 1)));
                worst = Math.Max(worst, Stretch(face, fall, P(1, 1), P(0, 1), P(1, 0)));
            }
        }
        Assert.True(quads > 100, $"only {quads} rock quads");
        Assert.True(worst <= 2.25f, $"the ledge map stretches rock {worst:0.00} times");
    }

    // The ratio of the map's greatest to least metres per metre over triangle (a, b, c).
    private static float Stretch(RockFace face, Vector2 fall, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 e1 = b - a, e2 = c - a, t1 = e1.Normalized(), t2 = (e2 - (t1 * e2.Dot(t1))).Normalized();
        Vector2 m1 = face.Map(b, fall) - face.Map(a, fall), m2 = face.Map(c, fall) - face.Map(a, fall);
        // The map's matrix in the triangle's own frame, M times the inverse of the edges' coordinates in it.
        float ea = e1.Dot(t1), eb = e2.Dot(t1), ed = e2.Dot(t2);
        float j11 = m1.X / ea, j21 = m1.Y / ea, j12 = (m2.X - (j11 * eb)) / ed, j22 = (m2.Y - (j21 * eb)) / ed;
        float sum = (j11 * j11) + (j12 * j12) + (j21 * j21) + (j22 * j22), det = MathF.Abs((j11 * j22) - (j12 * j21));
        float root = MathF.Sqrt(Math.Max((sum * sum) - (4f * det * det), 0f));
        return MathF.Sqrt((sum + root) / Math.Max(sum - root, 1e-9f));
    }

    // The longest stretch, metres, over which the outline of `field` lies within 4 m of a quad side between rock and
    // other ground. It is walked every 2 m along each side, on through straight runs of such sides.
    internal static (float Metres, float X, float Z) LongestRunOnTheQuads(GeneratedWorld.Grid g, Func<float, float, float> field)
    {
        float m = GeneratedWorld.MeshMetres, x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        var longest = (Metres: 0f, X: 0f, Z: 0f);
        bool Rock(int qx, int qz) => g.GroundAt(qx, qz) == GeneratedWorld.Ground.Rock;
        bool Near(float x, float z, float nx, float nz) =>
            Math.Sign(field(x - (4f * nx), z - (4f * nz))) != Math.Sign(field(x + (4f * nx), z + (4f * nz)));
        // Lines of constant x (sides between columns) and of constant z (between rows).
        for (int across = 0; across < 2; across++)
        {
            for (int line = 1; line < g.Quads; line++)
            {
                float run = 0f;
                for (int q = 0; q < g.Quads; q++)
                {
                    bool side = across == 0 ? Rock(line - 1, q) != Rock(line, q) : Rock(q, line - 1) != Rock(q, line);
                    if (!side)
                    {
                        run = 0f;
                        continue;
                    }
                    for (float s = 0f; s < m; s += 2f)
                    {
                        float x = across == 0 ? x0 + (line * m) : x0 + (q * m) + s, z = across == 0 ? z0 + (q * m) + s : z0 + (line * m);
                        run = Near(x, z, across == 0 ? 1f : 0f, across == 0 ? 0f : 1f) ? run + 2f : 0f;
                        longest = run > longest.Metres ? (run, x, z) : longest;
                    }
                }
            }
        }
        return longest;
    }

    // Points every 8 m over the non-rock quads beside rock.
    private static System.Collections.Generic.IEnumerable<(float X, float Z)> NearRock(GeneratedWorld.Grid g)
    {
        float m = GeneratedWorld.MeshMetres, x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        for (int qz = 1; qz < g.Quads - 1; qz++)
        {
            for (int qx = 1; qx < g.Quads - 1; qx++)
            {
                if (g.GroundAt(qx, qz) == GeneratedWorld.Ground.Rock || !g.Face!.RockWithin(qx, qz, 1))
                    continue;
                for (float b = 4f; b < m; b += 8f)
                {
                    for (float a = 4f; a < m; a += 8f)
                        yield return (x0 + (qx * m) + a, z0 + (qz * m) + b);
                }
            }
        }
    }
}
