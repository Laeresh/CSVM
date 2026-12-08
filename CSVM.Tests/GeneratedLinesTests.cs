using System;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The line layer (<see cref="GeneratedLines"/>) on solved appalachia worlds. The river falls to its mouth through
/// water gaps, and creeks meet it at its level. Lines fold at the border and keep off pins and pads. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedLinesTests
{
    private static readonly Lazy<GeneratedWorld.Grid> One = new(() => ParallelRidgesTests.Solve(1));

    private static readonly Lazy<GeneratedWorld.Grid> Pinned = new(() => SolvePinned(2));

    private static BiomeProfile.LineTune Tune => ParallelRidgesTests.Profile.Lines;

    /// <summary>The appalachia profile lays its river and creeks on every seed. The other biomes lay no water line. The islands
    /// carry the group inert; the Plains and the desert use it for an open rail alone.</summary>
    [Fact]
    public void OnlyTheRidgeAndValleyProfileLaysWater()
    {
        Assert.Equal(1.0, Tune.SeedShare);
        foreach (var other in BiomeProfile.Known.Where(b => b != "appalachia").Select(BiomeProfile.Named))
        {
            Assert.Equal((0, string.Empty), (other!.Lines.HollowCreeks, other.Lines.BedTexture));
        }
        Assert.Equal(0.0, BiomeProfile.Named("islands")!.Lines.SeedShare);
        Assert.NotNull(One.Value.Lines?.River);
        Assert.Empty(GeneratedWorld.Solve(TileSolverTests.Desert, 1)!.Lines?.All ?? Array.Empty<GeneratedLines.Line>());
    }

    /// <summary>Every line's water only falls toward its mouth, and most of the river's fall is in its gaps.</summary>
    [Fact]
    public void TheWaterFallsToTheMouth() => AssertFalls(One.Value);

    /// <summary>The river crosses at least two ridges, each through a notch cut down to its water.</summary>
    [Fact]
    public void TheRiverCutsWaterGaps() => AssertGaps(One.Value);

    /// <summary>A creek ends on its stem at the stem's own water height.</summary>
    [Fact]
    public void CreeksMeetTheStemAtItsLevel() => AssertJoins(One.Value);

    /// <summary>A creek is about its slope width where its water falls steeply, and wider where it runs level. The easing
    /// reaches a little way in, the width never jumps between neighbouring points, and it never narrows above the last steep stretch.</summary>
    [Fact]
    public void ACreekNarrowsDownASlope()
    {
        var g = One.Value;
        var t = g.Profile.Lines;
        int steep = 0, narrow = 0, level = 0;
        foreach (var line in g.Lines!.All.Where(l => l.Kind == GeneratedLines.LineKind.Creek))
        {
            var p = line.Points;
            int lastSteep = Enumerable.Range(8, Math.Max(0, p.Count - 16)).LastOrDefault(k => (p[k - 8].Water - p[k + 8].Water) / (p[k + 8].Along - p[k - 8].Along) > t.CreekSlopeGrade);
            for (int k = 8; k < p.Count - 8; k++)
            {
                float grade = (p[k - 8].Water - p[k + 8].Water) / (p[k + 8].Along - p[k - 8].Along);
                if (grade > 2f * t.CreekSlopeGrade)
                {
                    steep++;
                    narrow += p[k].Width <= t.CreekSlopeWidth + 0.5f ? 1 : 0;
                    Assert.True(p[k].Width <= t.CreekSlopeWidth + 3f, $"creek {line.Id} at {p[k].Along:0} m: {p[k].Width:0.0} m wide on grade {grade:0.000}");
                }
                if (grade < 0.1f * t.CreekSlopeGrade && p[k].Width > t.CreekSlopeWidth + 2f)
                    level++;
                Assert.True(MathF.Abs(p[k].Width - p[k - 1].Width) < 1.5f, $"creek {line.Id} jumps at {p[k].Along:0} m");
                Assert.True(k > lastSteep || p[k].Width >= p[k - 1].Width - 1e-4f, $"creek {line.Id} narrows at {p[k].Along:0} m");
            }
        }
        Assert.True(steep > 20 && narrow > 0.85f * steep && level > 20, $"{narrow} of {steep} steep points narrow, {level} wide level points");
    }

    /// <summary>Lines fold at the border as the ground does. Mirrored points lie as far from a line, and the water is level in
    /// the border block.</summary>
    [Fact]
    public void TheBorderFoldsTheLines() => AssertFold(One.Value);

    /// <summary>No line's bed or carve comes within the pin margin of a pinned site, or onto a pad.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void LinesKeepOffPinsAndPads()
    {
        Assert.NotEmpty(Pinned.Value.Pinned);
        AssertClear(Pinned.Value);
        AssertClear(One.Value);
    }

    /// <summary>The same rules on seeds 1 to 8, free and pinned.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void LinesHoldOverManySeeds()
    {
        for (int seed = 1; seed <= 8; seed++)
        {
            var g = ParallelRidgesTests.Solve(seed);
            AssertFalls(g);
            AssertGaps(g);
            AssertJoins(g);
            AssertFold(g);
            AssertClear(g);
            AssertClear(SolvePinned(seed));
        }
    }

    private static GeneratedWorld.Grid SolvePinned(int seed)
    {
        var tiles = SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, "appalachia.json")), ParallelRidgesTests.Profile);
        var strike = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, (ulong)seed);
        return GeneratedWorld.Solve(tiles, seed, GeneratedSites.PinsFor(strike, tiles, false), false)!;
    }

    private static void AssertFalls(GeneratedWorld.Grid g)
    {
        var lines = g.Lines!;
        foreach (var line in lines.All)
        {
            for (int k = 0; k + 1 < line.Points.Count; k++)
            {
                Assert.True(line.Points[k + 1].Water <= line.Points[k].Water + 1e-4f, $"seed {g.Seed} line {line.Id} rises at {line.Points[k].Along:F0} m");
            }
        }
        var p = lines.River!.Points;
        float fall = p[0].Water - p[^1].Water, inGaps = 0f;
        for (int k = 0; k + 1 < p.Count; k++)
        {
            inGaps += p.Any(q => q.Gap && MathF.Abs(q.Along - p[k].Along) < 300f) ? p[k].Water - p[k + 1].Water : 0f;
        }
        Assert.True(fall > 2f * Tune.RapidMin, $"seed {g.Seed} river falls {fall:F1} m");
        Assert.True(inGaps >= 0.5f * fall, $"seed {g.Seed} gaps take {inGaps:F1} of {fall:F1} m");
        int dry = p.Count(q => g.HeightAt(q.At.X, q.At.Y) > q.Water + 1f);
        Assert.True(dry < p.Count / 20, $"seed {g.Seed}: ground over the water at {dry} of {p.Count} river points");
    }

    private static void AssertGaps(GeneratedWorld.Grid g)
    {
        var lines = g.Lines!;
        var f = g.ParallelRidges!;
        Assert.True(lines.Gaps.Count >= 2, $"seed {g.Seed} lays {lines.Gaps.Count} gaps");
        foreach (var gap in lines.Gaps)
        {
            float water = GeneratedLines.At(lines.River!, gap.Along).Water;
            Assert.True(g.HeightAt(gap.At.X, gap.At.Y) < water + 3f, $"seed {g.Seed} gap at {gap.At} stands over its water");
            int r = Enumerable.Range(0, f.Count).First(i => f.IndexOf(i) == gap.Ridge);
            var beside = new[] { -1f, 1f }.Select(side => gap.Cut.Along + (side * (gap.Cut.HalfWidth + 600f))).Select(s => g.Centre + (s * f.Along) + (f.Line(r, s) * f.Across)).Max(q => g.HeightAt(q.X, q.Y));
            Assert.True(beside > water + 100f, $"seed {g.Seed} gap at {gap.At} is no notch: the ridge beside it stands {beside - water:F0} m over the water");
        }
    }

    private static void AssertJoins(GeneratedWorld.Grid g)
    {
        var lines = g.Lines!;
        foreach (var creek in lines.All.Where(l => l.Into >= 0))
        {
            var stem = lines.All[creek.Into];
            var at = GeneratedLines.At(stem, creek.IntoAlong);
            Assert.Equal(at.Water, creek.Points[^1].Water, 0.05f);
            Assert.True(lines.DistanceTo(stem, creek.Points[^1].At.X, creek.Points[^1].At.Y) < 0.5f * at.Width, $"seed {g.Seed} creek {creek.Id} stops short of its stem");
        }
    }

    private static void AssertFold(GeneratedWorld.Grid g)
    {
        var lines = g.Lines!;
        float half = g.HalfExtent, block = g.BorderMetres;
        for (float a = -half; a <= half; a += 128f)
        {
            foreach (var sign in new[] { -1f, 1f })
            {
                float inner = sign * (half - block), outer = sign * half;
                Assert.Equal(lines.Nearest(g.Centre.X + inner, g.Centre.Y + a)!.Value.Distance, lines.Nearest(g.Centre.X + outer, g.Centre.Y + a)!.Value.Distance, 0.5f);
                Assert.Equal(lines.Nearest(g.Centre.X + a, g.Centre.Y + inner)!.Value.Distance, lines.Nearest(g.Centre.X + a, g.Centre.Y + outer)!.Value.Distance, 0.5f);
            }
        }
        foreach (var line in lines.All)
        {
            var p = line.Points;
            for (int k = 0; k + 1 < p.Count; k++)
            {
                Assert.True(p[k].At.DistanceTo(p[k + 1].At) < 40f, $"seed {g.Seed} line {line.Id} jumps at {p[k].Along:F0} m");
                bool blocked = Math.Max(MathF.Abs(p[k].At.X - g.Centre.X), MathF.Abs(p[k].At.Y - g.Centre.Y)) > half - block;
                bool next = Math.Max(MathF.Abs(p[k + 1].At.X - g.Centre.X), MathF.Abs(p[k + 1].At.Y - g.Centre.Y)) > half - block;
                Assert.True(!(blocked && next) || p[k].Water == p[k + 1].Water, $"seed {g.Seed} line {line.Id} falls in the border block");
            }
        }
    }

    private static void AssertClear(GeneratedWorld.Grid g)
    {
        var lines = g.Lines!;
        var pads = g.Pads.Select(p => new Rect2(p.Position.X - p.Radius, p.Position.Z - p.Radius, 2f * p.Radius, 2f * p.Radius));
        foreach (var line in lines.All)
        {
            float carve = line.Kind == GeneratedLines.LineKind.River ? Tune.ChannelMetres + Tune.BankMetres : Tune.SwaleMetres;
            foreach (var p in line.Points)
            {
                foreach (var box in g.Pinned)
                {
                    Assert.True(Outside(box, p.At) >= Tune.PinMargin + (0.5f * p.Width), $"seed {g.Seed} line {line.Id} passes {Outside(box, p.At):F0} m from a pin");
                }
                foreach (var box in pads)
                {
                    Assert.True(Outside(box, p.At) >= (0.5f * p.Width) + carve, $"seed {g.Seed} line {line.Id} passes {Outside(box, p.At):F0} m from a pad");
                }
            }
        }
    }

    private static float Outside(Rect2 box, Vector2 q)
    {
        float dx = Math.Max(Math.Max(box.Position.X - q.X, q.X - box.End.X), 0f), dz = Math.Max(Math.Max(box.Position.Y - q.Y, q.Y - box.End.Y), 0f);
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }
}
