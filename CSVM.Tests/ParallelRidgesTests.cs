using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The ridge-and-valley field (<see cref="ParallelRidges"/>) on solved appalachia worlds. It checks one strike, capped
/// floors, one-sided steep flanks, the folded border, and lines that agree with the ground. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class ParallelRidgesTests
{
    // Appalachia seed 1, solved once for every test class that reads it: a solve costs about 20 s.
    internal static readonly Lazy<GeneratedWorld.Grid> SeedOne = new(() => Solve(1));

    private static Lazy<GeneratedWorld.Grid> One => SeedOne;

    internal static BiomeProfile Profile => BiomeProfile.Named("appalachia")!;

    /// <summary>The appalachia profile loads with the field on and its rock turned to the strike. The other biomes carry
    /// the group inert, with no rock turn, and lay no ridge.</summary>
    [Fact]
    public void OnlyTheRidgeAndValleyProfileLaysRidges()
    {
        var p = Profile;
        Assert.Equal(("appalachia", "C2"), (p.Biome, p.Chapter));
        Assert.Equal(1.0, p.ParallelRidges.SeedShare);
        Assert.Equal(new[] { BiomeProfile.Landlocked }, p.Sea.Layouts);
        var g = p.Grounds;
        Assert.All(new[] { g.Sand, g.Scrub, g.Rock, g.Paved, g.Beach }.SelectMany(k => new[] { k.Texture, k.Edge }).OfType<string>(),
            name => Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_ground", name + ".png.bin")), $"no ground picture {name}"));
        foreach (var other in BiomeProfile.Known.Where(b => b != "appalachia").Select(BiomeProfile.Named))
        {
            Assert.Equal((0.0, 0f), (other!.ParallelRidges.SeedShare, other.RockTurn));
        }
        var world = One.Value;
        Assert.NotNull(world.ParallelRidges);
        Assert.Equal(world.ParallelRidges!.Heading, world.RockTurn);
        var desert = GeneratedWorld.Solve(TileSolverTests.Desert, 1)!;
        Assert.Null(desert.ParallelRidges);
        Assert.Empty(desert.RidgeLines);
    }

    /// <summary>Every crest line runs along the one strike: its ends lie along it, and its points stray across it no further
    /// than the bend allows.</summary>
    [Fact]
    public void RidgesRunParallel() => AssertParallel(One.Value);

    /// <summary>Where two full ridges stand either side, a valley's floor is at least the least floor wide. It is never
    /// wider than the crests' spacing less the flanks' least run.</summary>
    [Fact]
    public void FloorsStayWithinTheirCap() => AssertFloors(One.Value);

    /// <summary>Every ridge's steep flank faces the same way across the strike, and takes about its share of the two runs.</summary>
    [Fact]
    public void TheSteepFlankFacesOneWay() => AssertAsymmetric(One.Value);

    /// <summary>The field folds at the border, mirrored about the block's middle. So the block's inner and outer edges
    /// match, and the repeated strip meets the map with no step.</summary>
    [Fact]
    public void TheBorderFoldsTheField()
    {
        var g = One.Value;
        var f = g.ParallelRidges!;
        float half = g.HalfExtent, block = g.BorderMetres, middle = half - (0.5f * block);
        for (float a = -half; a <= half; a += 256f)
        {
            foreach (var sign in new[] { -1f, 1f })
            {
                Assert.Equal(f.At(g.Centre.X + (sign * (half - block)), g.Centre.Y + a).Relief, f.At(g.Centre.X + (sign * half), g.Centre.Y + a).Relief, 0.01f);
                Assert.Equal(f.At(g.Centre.X + a, g.Centre.Y + (sign * (half - block))).Relief, f.At(g.Centre.X + a, g.Centre.Y + (sign * half)).Relief, 0.01f);
                for (float u = 64f; u < 0.5f * block; u += 192f)
                {
                    Assert.Equal(f.At(g.Centre.X + (sign * (middle - u)), g.Centre.Y + a).Relief, f.At(g.Centre.X + (sign * (middle + u)), g.Centre.Y + a).Relief, 0.01f);
                }
            }
        }
    }

    /// <summary>The read-back lines agree with the solved ground. A crest point stands over the ground either side of it. A
    /// saddle is the low point of its crest by about its depth. A valley line lies along its floor's low and falls.</summary>
    [Fact]
    public void TheLinesAgreeWithTheGround() => AssertLines(One.Value);

    /// <summary>The same checks over many seeds.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheFieldHoldsOverManySeeds()
    {
        for (int seed = 2; seed <= 12; seed++)
        {
            var g = Solve(seed);
            AssertParallel(g);
            AssertFloors(g);
            AssertAsymmetric(g);
            AssertLines(g);
        }
    }

    internal static GeneratedWorld.Grid Solve(int seed) =>
        GeneratedWorld.Solve(SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, "appalachia.json")), Profile), seed)!;

    private static float Across(ParallelRidges f, GeneratedWorld.Grid g, Vector3 p) => new Vector2(p.X - g.Centre.X, p.Z - g.Centre.Y).Dot(f.Across);

    private static float AlongOf(ParallelRidges f, GeneratedWorld.Grid g, Vector3 p) => new Vector2(p.X - g.Centre.X, p.Z - g.Centre.Y).Dot(f.Along);

    private static void AssertParallel(GeneratedWorld.Grid g)
    {
        var f = g.ParallelRidges!;
        var t = Profile.ParallelRidges;
        var lines = g.RidgeLines.Where(l => l.Crest.Count >= 32).ToList();
        Assert.True(lines.Select(l => l.Index).Distinct().Count() >= 4, $"only {lines.Count} long crest lines");
        foreach (var l in lines)
        {
            var d = new Vector2(l.Crest[^1].X - l.Crest[0].X, l.Crest[^1].Z - l.Crest[0].Z).Normalized();
            Assert.True(MathF.Abs(d.Dot(f.Along)) > MathF.Cos(Mathf.DegToRad(15f)), $"ridge {l.Index} runs {Mathf.RadToDeg(MathF.Acos(MathF.Abs(d.Dot(f.Along)))):F0} degrees off the strike");
            var across = l.Crest.Select(p => Across(f, g, p)).ToList();
            // A ridge bent off a held box strays by the bend too.
            Assert.True(across.Max() - across.Min() <= (3f * t.Meander) + 64f + (f.Bent > 0 ? ParallelRidges.BendMost : 0f), $"ridge {l.Index} strays {across.Max() - across.Min():F0} m across");
        }
    }

    // Each floor between two full ridges, sampled across the strike every 16 m at the valley line's points.
    private static void AssertFloors(GeneratedWorld.Grid g)
    {
        var f = g.ParallelRidges!;
        var t = Profile.ParallelRidges;
        int checkedFloors = 0;
        foreach (var v in g.ValleyLines)
        {
            for (int k = 0; k < v.Floor.Count; k += 8)
            {
                var p = v.Floor[k];
                // The border block mirrors the field, so a floor there is measured against its own reflection.
                if (Math.Max(MathF.Abs(p.X - g.Centre.X), MathF.Abs(p.Z - g.Centre.Y)) > g.HalfExtent - g.BorderMetres)
                {
                    continue;
                }
                float Relief(float off) => f.FlankRelief(p.X + (off * f.Across.X), p.Z + (off * f.Across.Y));
                // The two ridges either side; where they close in past the least floor and flanks, the flanks meet instead.
                var (lo, hi) = f.Bracket(AlongOf(f, g, p), Across(f, g, p));
                var model = f.Valley(lo, hi, AlongOf(f, g, p));
                float span = model.Span, mean = 0.5f * (model.HeightLo + model.HeightHi);
                if (Math.Min(model.HeightLo, model.HeightHi) < t.HeightMin - t.HeightVary || span < t.FloorMin + (t.FlankPerMetre * (mean + t.HeightVary)) + 64f)
                {
                    continue;
                }
                // Read from the flanks alone, so the floor's terraces, roll and fans are floor.
                float left = 0f, right = 0f, floorTop = 2f;
                while (left > -span && Relief(left - 16f) <= floorTop)
                {
                    left -= 16f;
                }
                while (right < span && Relief(right + 16f) <= floorTop)
                {
                    right += 16f;
                }
                bool Unfolded(float off) => Math.Max(MathF.Abs(p.X + (off * f.Across.X) - g.Centre.X), MathF.Abs(p.Z + (off * f.Across.Y) - g.Centre.Y)) < g.HalfExtent - g.BorderMetres;
                if (!Unfolded(left) || !Unfolded(right))
                {
                    continue;
                }
                // Trimmed back to 2 m from each end, so the toes do not count.
                while (left < 0f && Relief(left) > floorTop)
                {
                    left += 16f;
                }
                while (right > 0f && Relief(right) > floorTop)
                {
                    right -= 16f;
                }
                float width = right - left, cap = span - (1700f + (6f * Math.Max(mean - 300f, 0f)));
                Assert.True(width >= t.FloorMin - 64f, $"floor {width:F0} m under the least at {p}");
                Assert.True(width <= cap + 64f, $"floor {width:F0} m over its cap {cap:F0} at {p}");
                checkedFloors++;
            }
        }
        Assert.True(checkedFloors >= 20, $"only {checkedFloors} floors checked");
    }

    // From a crest point each way across the strike to the floor: the steep side is the shorter run, on the same side for all.
    private static void AssertAsymmetric(GeneratedWorld.Grid g)
    {
        var f = g.ParallelRidges!;
        var t = Profile.ParallelRidges;
        var shares = new List<float>();
        var ridge = new List<float>();
        foreach (var l in g.RidgeLines)
        {
            for (int k = 8; k < l.Crest.Count - 8; k += 16)
            {
                var p = l.Crest[k];
                float Run(float sign)
                {
                    float off = 0f;
                    while (off < 4000f && f.FlankRelief(p.X + (sign * off * f.Across.X), p.Z + (sign * off * f.Across.Y)) > 2f)
                    {
                        off += 16f;
                    }
                    // A run reaching into the border block meets the mirrored field, not its own floor.
                    float x = p.X + (sign * off * f.Across.X) - g.Centre.X, z = p.Z + (sign * off * f.Across.Y) - g.Centre.Y;
                    return Math.Max(MathF.Abs(x), MathF.Abs(z)) < g.HalfExtent - g.BorderMetres ? off : float.NaN;
                }
                if (f.At(p.X, p.Z).Relief < t.HeightMin - t.HeightVary - t.KnobHeight)
                {
                    continue;
                }
                float steep = Run(f.SteepSign), gentle = Run(-f.SteepSign);
                if (float.IsNaN(steep + gentle))
                {
                    continue;
                }
                ridge.Add(steep / (steep + gentle));
            }
            // Where two ridges close in, one flank can run into its neighbour's; each ridge's middle share is the test.
            if (ridge.Count >= 3)
            {
                float middle = ridge.OrderBy(s => s).ElementAt(ridge.Count / 2);
                Assert.True(middle < 0.5f, $"ridge {l.Index}'s steep flank takes {middle:F2} of the runs");
            }
            shares.AddRange(ridge);
            ridge.Clear();
        }
        Assert.True(shares.Count >= 16, $"only {shares.Count} crest points checked");
        float median = shares.OrderBy(s => s).ElementAt(shares.Count / 2);
        Assert.InRange(median, t.SteepShare - 0.08f, t.SteepShare + 0.08f);
    }

    // A held box reaches its hold metres past a large pad's set piece, up to three cells across.
    private static bool NearPad(GeneratedWorld.Grid g, Vector3 p) =>
        g.Pads.Any(pad => new Vector2(pad.Position.X - p.X, pad.Position.Z - p.Z).Length() < pad.Radius + 2800f)
        || g.Pinned.Any(box => box.Grow(1000f).HasPoint(new Vector2(p.X, p.Z)));

    private static void AssertLines(GeneratedWorld.Grid g)
    {
        var f = g.ParallelRidges!;
        var t = Profile.ParallelRidges;
        foreach (var l in g.RidgeLines)
        {
            foreach (var p in l.Crest)
            {
                Assert.Equal(g.HeightAt(p.X, p.Z), p.Y, 0.01f);
            }
            for (int k = 0; k < l.Crest.Count; k += 4)
            {
                var p = l.Crest[k];
                // In a saddle or a nose the ridge stands lower than a neighbour's flank can reach; a pad or a pin holds the field down.
                if (f.At(p.X, p.Z).Relief < t.HeightMin - t.HeightVary - t.KnobHeight || NearPad(g, p))
                {
                    continue;
                }
                foreach (var sign in new[] { -1f, 1f })
                {
                    float side = g.HeightAt(p.X + (sign * 128f * f.Across.X), p.Z + (sign * 128f * f.Across.Y));
                    Assert.True(side <= p.Y + 2f, $"ground {side - p.Y:F1} m over ridge {l.Index}'s crest at {p}");
                }
            }
            foreach (var s in l.Saddles)
            {
                float at = AlongOf(f, g, s.Position);
                // A gap's walls fall past any saddle near it.
                if (g.RidgeGaps.Any(gap => gap.Index == l.Index && MathF.Abs(gap.Along - at) < gap.HalfWidth + (2f * t.SaddleWidth)))
                {
                    continue;
                }
                var near = l.Crest.Where(c => MathF.Abs(AlongOf(f, g, c) - at) <= 0.5f * t.SaddleWidth).ToList();
                // The crest's knobs and sags ride over the saddle too.
                Assert.True(near.Min(c => c.Y) >= s.Position.Y - 8f - t.KnobHeight, $"ridge {l.Index}'s saddle at {s.Position} is not its low");
                var shoulders = l.Crest.Where(c => MathF.Abs(MathF.Abs(AlongOf(f, g, c) - at) - (2f * t.SaddleWidth)) <= 64f).ToList();
                if (shoulders.Count > 0)
                {
                    float dip = shoulders.Average(c => c.Y) - s.Position.Y;
                    Assert.True(MathF.Abs(dip - s.Depth) <= (2f * t.HeightVary) + t.KnobHeight, $"ridge {l.Index}'s saddle at {s.Position} dips {dip:F0} m, not {s.Depth:F0}");
                }
            }
        }
        foreach (var v in g.ValleyLines.Where(v => v.Floor.Count >= 32))
        {
            for (int k = 0; k < v.Floor.Count; k += 4)
            {
                var p = v.Floor[k];
                // A coal town's tipple pad and spoil heaps reshape the floor after the line is read.
                // So does a camp's levelled ground, which eases out past its reach.
                if (g.CoalTowns.Any(c => c.Bounds.HasPoint(new Vector2(p.X, p.Z))) || g.Camps.Any(c => c.Reach.Grow(120f).HasPoint(new Vector2(p.X, p.Z))))
                {
                    continue;
                }
                Assert.Equal(g.HeightAt(p.X, p.Z), p.Y, 0.01f);
                foreach (var sign in new[] { -1f, 1f })
                {
                    var (sx, sz) = (p.X + (sign * 160f * f.Across.X), p.Z + (sign * 160f * f.Across.Y));
                    // A river or creek carves its bed below the floor's middle line. So does a rail's cut, and the
                    // ground carries its edge one height sample further.
                    if ((g.Lines?.Near(sx, sz, 0f) ?? false) || (g.Lines?.Rail?.Near(sx, sz, g.Spacing) ?? false))
                    {
                        continue;
                    }
                    float side = g.HeightAt(sx, sz);
                    Assert.True(side >= p.Y - 12f,$"ground {p.Y - side:F1} m under valley {v.Below}'s line at {p}");
                }
            }
            float length = AlongOf(f, g, v.Floor[^1]) - AlongOf(f, g, v.Floor[0]);
            // The swell outweighs the fall over a valley, so the fall is read from the field, the swell from the ground. A
            // river's valley falls as its regrade does (GeneratedLines.Fall), and every line runs downhill.
            float Designed(Vector3 p) => g.Lines?.Fall(p.X, p.Z, f.At(p.X, p.Z).Fall, 0f) ?? f.At(p.X, p.Z).Fall;
            float drop = (Designed(v.Floor[0]) - Designed(v.Floor[^1])) / MathF.Abs(length);
            Assert.True(drop >= -1e-5f, $"valley {v.Below} runs uphill, {drop:F5}");
            Assert.True(MathF.Abs(drop - v.Fall) <= Math.Max(0.05f * v.Fall, 1e-5f), $"valley {v.Below} falls {drop:F5}, not {v.Fall:F5}");
        }
    }
}

/// <summary>The gaps the ridge field cuts where a ridge meets a held box. Seed 8's large pad needs one.</summary>
[Trait("Tier", "Quick")]
public class ParallelRidgeGapsTests
{
    private static readonly Lazy<GeneratedWorld.Grid> Eight = new(() => ParallelRidgesTests.Solve(8));

    /// <summary>Within a held box and its gap margin no 64 m slope is steeper than the steep flanks' 90th percentile. So a
    /// ridge that met the box is gapped, not notched. A gap is cut on this seed.</summary>
    [Fact]
    public void AHeldBoxSitsInAGap()
    {
        Assert.NotEmpty(Eight.Value.RidgeGaps);
        AssertGapped(Eight.Value);
    }

    /// <summary>The same on the other seeds whose large pad sat on a ridge, which the steering and bends cleared.</summary>
    [Theory]
    [Trait("Tier", "Release")]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void HeldBoxesSitInGaps(int seed) => AssertGapped(ParallelRidgesTests.Solve(seed));

    private static void AssertGapped(GeneratedWorld.Grid g)
    {
        var f = g.ParallelRidges!;
        var t = ParallelRidgesTests.Profile.ParallelRidges;
        float Slope(int i, int j)
        {
            float dx = g.At(Math.Min(i + 1, g.Samples - 1), j) - g.At(Math.Max(i - 1, 0), j), dz = g.At(i, Math.Min(j + 1, g.Samples - 1)) - g.At(i, Math.Max(j - 1, 0));
            return MathF.Sqrt((dx * dx) + (dz * dz)) / (2f * g.Spacing);
        }
        Vector2 World(int i, int j) => new(g.Centre.X - g.HalfExtent + (i * g.Spacing), g.Centre.Y - g.HalfExtent + (j * g.Spacing));

        // The steep flanks' slopes over the unfolded grid: points on the steep side of their valley, off the floor.
        var steep = new List<float>();
        float inner = g.HalfExtent - g.BorderMetres;
        for (int j = 0; j < g.Samples; j += 4)
        {
            for (int i = 0; i < g.Samples; i += 4)
            {
                var p = World(i, j) - g.Centre;
                if (Math.Max(MathF.Abs(p.X), MathF.Abs(p.Y)) > inner || f.FlankRelief(p.X + g.Centre.X, p.Y + g.Centre.Y) < 20f)
                {
                    continue;
                }
                float s = p.Dot(f.Along), across = p.Dot(f.Across);
                var (lo, hi) = f.Bracket(s, across);
                var v = f.Valley(lo, hi, s);
                bool onSteep = f.SteepSign > 0 ? across - v.LineLo < v.RunLo : v.LineHi - across < v.RunHi;
                if (onSteep)
                {
                    steep.Add(Slope(i, j));
                }
            }
        }
        float p90 = steep.OrderBy(x => x).ElementAt(9 * steep.Count / 10);

        var boxes = g.Pinned.Select(b => b.Grow(t.GapMargin)).Concat(g.Pads.Where(p => p.Radius >= 400f)
            .Select(p => new Rect2(p.Position.X - p.Radius - t.GapMargin, p.Position.Z - p.Radius - t.GapMargin, 2f * (p.Radius + t.GapMargin), 2f * (p.Radius + t.GapMargin))));
        foreach (var box in boxes)
        {
            for (int j = 0; j < g.Samples; j++)
            {
                for (int i = 0; i < g.Samples; i++)
                {
                    if (box.HasPoint(World(i, j)))
                    {
                        Assert.True(Slope(i, j) <= p90, $"slope {Slope(i, j):F2} at {World(i, j)} in the held box {box}, over the steep flanks' p90 {p90:F2}");
                    }
                }
            }
        }
    }
}
