using System;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The rail line (<see cref="GeneratedRail"/>) on solved appalachia worlds. It holds its grade and curve limits and stays
/// dry and off pins. It never dams a line, and it crosses water only on a bridge or a recorded span. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedRailTests
{
    private static readonly Lazy<GeneratedWorld.Grid> One = ParallelRidgesTests.SeedOne;

    private static BiomeProfile.LineTune Tune => ParallelRidgesTests.Profile.Lines;

    /// <summary>The appalachia profile lays its rail beside the river on every world. The islands carry the rail keys inert;
    /// the Plains and the desert route theirs open (<see cref="GeneratedOpenRailTests"/>).</summary>
    [Fact]
    public void TheRidgeAndValleyProfileLaysARiverRail()
    {
        Assert.Equal((1.0, BiomeProfile.LineTune.RiverRoute), (Tune.RailShare, Tune.RailRoute));
        var islands = BiomeProfile.Named("islands")!.Lines;
        Assert.Equal((0.0, 0f, string.Empty), (islands.RailShare, islands.RailGrade, islands.RailTexture));
        Assert.NotNull(One.Value.Lines?.Rail);
    }

    /// <summary>No 16 m step is steeper than the profile's grade, and no curve over 128 m is tighter than its radius.</summary>
    [Fact]
    public void TheGradeAndCurvesHold() => AssertGeometry(One.Value);

    /// <summary>No built point of the formation, its centre or either edge, lies in water.</summary>
    [Fact]
    public void TheBedIsNeverUnderWater() => AssertDry(One.Value);

    /// <summary>Where the rail passes, the ground at a line's water is no higher than with no rail laid, unless it stays under the water.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheEarthworkNeverDamsALine() => AssertNoDam(One.Value);

    /// <summary>Every place the line meets water lies on a creek bridge or a recorded viaduct or tunnel span.</summary>
    [Fact]
    public void EveryCrossingHasABridgeOrASpan() => AssertCrossings(One.Value);

    /// <summary>The line crosses the river once, on a viaduct of 150 to 400 m carrying it 15 to 30 m over the water.</summary>
    [Fact]
    public void TheRiverIsCrossedOnOneViaduct() => AssertViaduct(One.Value);

    /// <summary>Outside a tunnel's span the drawn ground never stands over the formation, at its middle or either edge.</summary>
    [Fact]
    public void TheTrackIsNeverBuried() => AssertUnburied(One.Value);

    /// <summary>Two to four level sidings of 200 to 400 m, each with its heading, and the line keeps off a pinned site.</summary>
    [Fact]
    public void SidingsAndPinsHold()
    {
        AssertSidings(One.Value);
        AssertClear(SolvePinned(2));
    }

    /// <summary>The line is carried on beside the river through the border block. It meets its image at the mirror, square
    /// and level, where the ridge field rounds the fold.</summary>
    [Fact]
    public void TheLineMeetsItsImageAtTheMirror() => GeneratedOpenRailTests.AssertMirrors(One.Value);

    /// <summary>Each siding leaves the main line at a switch at both ends, its diverging rails drawn over the shared ballast.</summary>
    [Fact]
    public void EachSidingLeavesOnATurnout() => GeneratedOpenRailTests.AssertTurnouts(One.Value);

    /// <summary>The same rules on seeds 1 to 8, and a tunnel on at least four of them (about two seeds in three).</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheRailHoldsOverManySeeds()
    {
        int tunnels = 0;
        for (int seed = 1; seed <= 8; seed++)
        {
            var g = ParallelRidgesTests.Solve(seed);
            tunnels += g.Lines!.Rail!.Tunnels.Count > 0 ? 1 : 0;
            AssertViaduct(g);
            AssertUnburied(g);
            AssertGeometry(g);
            AssertDry(g);
            AssertNoDam(g);
            AssertCrossings(g);
            AssertSidings(g);
            GeneratedOpenRailTests.AssertMirrors(g);
            AssertClear(SolvePinned(seed));
        }
        Assert.InRange(tunnels, 4, 8);
    }

    private static GeneratedWorld.Grid SolvePinned(int seed)
    {
        var tiles = SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, "appalachia.json")), ParallelRidgesTests.Profile);
        var strike = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, (ulong)seed);
        return GeneratedWorld.Solve(tiles, seed, GeneratedSites.PinsFor(strike, tiles, false), false)!;
    }

    private static void AssertGeometry(GeneratedWorld.Grid g)
    {
        var p = g.Lines!.Rail!.Line.Points;
        for (int k = 1; k < p.Count; k++)
        {
            float grade = MathF.Abs(p[k].Water - p[k - 1].Water) / (p[k].Along - p[k - 1].Along);
            Assert.True(grade <= Tune.RailGrade + 1e-4f, $"seed {g.Seed} grade {grade:P2} at {p[k].Along:F0} m");
        }
        for (int k = 4; k + 4 < p.Count; k++)
        {
            float r = GeneratedRail.Radius(p[k - 4].At, p[k].At, p[k + 4].At);
            Assert.True(r >= Tune.RailRadius, $"seed {g.Seed} radius {r:F0} m at {p[k].Along:F0} m");
        }
    }

    private static void AssertDry(GeneratedWorld.Grid g)
    {
        var lines = g.Lines!;
        var rail = lines.Rail!;
        foreach (var q in rail.Line.Points.Where(q => Built(rail, q.Along)))
        {
            var side = new Vector2(-q.Direction.Y, q.Direction.X) * rail.HalfWidth;
            foreach (var at in new[] { q.At, q.At + side, q.At - side })
            {
                Assert.True(lines.WaterAt(at.X, at.Y) == null, $"seed {g.Seed} bed in water at {q.Along:F0} m");
            }
        }
    }

    private static void AssertNoDam(GeneratedWorld.Grid g)
    {
        var lines = g.Lines!;
        var rail = lines.Rail!;
        var bare = Bare(g.Seed);
        foreach (var line in lines.All)
        {
            // A point the ridge field's rounded fold moves is not where its water shows, so its ground is not its bed.
            foreach (var p in line.Points.Where(p => rail.Nearest(p.At.X, p.At.Y, 150f) != null && lines.Fold(p.At.X, p.At.Y).DistanceTo(p.At) < 1f))
            {
                float with = g.HeightAt(p.At.X, p.At.Y), without = bare.HeightAt(p.At.X, p.At.Y);
                Assert.True(with < p.Water || with <= without + 0.01f, $"seed {g.Seed} line {line.Id} raised {with - without:F2} m over its water at {p.Along:F0} m");
            }
        }
    }

    // The same world with no rail laid: its 64 m mesh already stands over a creek's water here and there.
    private static GeneratedWorld.Grid Bare(int seed)
    {
        var profile = ParallelRidgesTests.Profile;
        profile = profile with { Lines = profile.Lines with { RailShare = 0 } };
        return GeneratedWorld.Solve(SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, "appalachia.json")), profile), seed)!;
    }
    private static void AssertCrossings(GeneratedWorld.Grid g)
    {
        var lines = g.Lines!;
        var rail = lines.Rail!;
        foreach (var q in rail.Line.Points.Where(q => lines.WaterAt(q.At.X, q.At.Y) != null))
        {
            Assert.False(Built(rail, q.Along), $"seed {g.Seed} line meets water off a bridge at {q.Along:F0} m");
        }
    }

    private static void AssertViaduct(GeneratedWorld.Grid g)
    {
        var lines = g.Lines!;
        var rail = lines.Rail!;
        var v = Assert.Single(rail.Viaducts);
        Assert.InRange(v.To - v.From, 140f, 400f);
        var over = rail.Line.Points.Where(q => q.Along >= v.From && q.Along <= v.To).MinBy(q => lines.DistanceTo(lines.River!, q.At.X, q.At.Y));
        Assert.InRange(over.Water - v.Water, 28f, 40f);
        Assert.True(v.Width > 0f, $"seed {g.Seed} viaduct records no river width");
    }

    private static void AssertUnburied(GeneratedWorld.Grid g)
    {
        var rail = g.Lines!.Rail!;
        foreach (var q in rail.Line.Points.Where(q => !rail.Tunnels.Any(s => q.Along >= s.From && q.Along <= s.To)))
        {
            var side = new Vector2(-q.Direction.Y, q.Direction.X) * rail.HalfWidth;
            foreach (var at in new[] { q.At, q.At + side, q.At - side })
            {
                Assert.True(g.HeightAt(at.X, at.Y) <= q.Water + 0.01f, $"seed {g.Seed} ground {g.HeightAt(at.X, at.Y) - q.Water:F2} m over the rail at {q.Along:F0} m");
            }
        }
    }

    private static void AssertSidings(GeneratedWorld.Grid g)
    {
        var rail = g.Lines!.Rail!;
        Assert.InRange(rail.Sidings.Count, Tune.SidingsMin, Tune.SidingsMax);
        foreach (var s in rail.Sidings)
        {
            Assert.InRange(s.Length, Tune.SidingMin, Tune.SidingMax);
            Assert.True(float.IsFinite(s.Heading) && Math.Abs(s.Side) == 1, $"seed {g.Seed} siding at {s.From:F0} m");
        }
    }

    private static void AssertClear(GeneratedWorld.Grid g)
    {
        Assert.NotEmpty(g.Pinned);
        var rail = g.Lines!.Rail!;
        foreach (var p in rail.Line.Points)
        {
            foreach (var box in g.Pinned)
            {
                Assert.True(Outside(box, p.At) >= Tune.PinMargin + rail.HalfWidth, $"seed {g.Seed} rail passes {Outside(box, p.At):F0} m from a pin");
            }
        }
    }

    private static bool Built(GeneratedRail rail, float along) => !rail.Unbuilt(along) && !rail.Bridges.Any(b => along >= b.From && along <= b.To);

    private static float Outside(Rect2 box, Vector2 q)
    {
        float dx = Math.Max(Math.Max(box.Position.X - q.X, q.X - box.End.X), 0f), dz = Math.Max(Math.Max(box.Position.Y - q.Y, q.Y - box.End.Y), 0f);
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }
}
