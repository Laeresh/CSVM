using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The open route's rail (<see cref="RailRoute"/>) on solved Plains and desert worlds. It holds its grade and curve
/// limits, stays out of the sea and off pins and large pads, and is never buried. Every wash it meets is bridged, and a
/// recorded viaduct leaves its ground alone. Sites keep off its earthwork. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedOpenRailTests
{
    private static readonly Lazy<GeneratedWorld.Grid> Plains = new(() => Solve("plains", 1));

    private static readonly Lazy<GeneratedWorld.Grid> Desert = new(() => Solve("desert", 17));

    /// <summary>The Plains and the desert route open; the islands carry the rail keys inert. Every profile names nine skirt
    /// tints, and each named track picture and its far twin are on disk.</summary>
    [Fact]
    public void TheDryBiomesRouteOpen()
    {
        foreach (string biome in new[] { "plains", "desert" })
        {
            var t = BiomeProfile.Named(biome)!.Lines;
            Assert.Equal(BiomeProfile.LineTune.OpenRoute, t.RailRoute);
            Assert.InRange(t.RailShare, 0.5, 1.0);
            Assert.True(t.RailCurve >= t.RailRadius, $"{biome} curves under its radius limit");
        }
        Assert.Equal((0.0, string.Empty), (BiomeProfile.Named("islands")!.Lines.RailShare, BiomeProfile.Named("islands")!.Lines.RailTexture));
        foreach (var t in BiomeProfile.Known.Select(b => BiomeProfile.Named(b)!.Lines))
        {
            Assert.Equal(9, t.RailSkirt.Count);
            foreach (string stem in t.RailTexture.Length == 0 ? Array.Empty<string>() : new[] { t.RailTexture, t.RailTexture + "_far" })
            {
                Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_ground", stem + ".png.bin")), stem);
            }
        }
    }

    /// <summary>No 16 m step is steeper than the profile's grade and no curve tighter than its radius. The line runs from one
    /// edge of the map's inner square to the opposite one.</summary>
    [Fact]
    public void TheGradeAndCurvesHold()
    {
        AssertGeometry(Plains.Value);
        AssertGeometry(Desert.Value);
    }

    /// <summary>The Plains' line takes at least two broad curves between its square leads, within the grade and radius limits.</summary>
    [Fact]
    public void ThePlainsLineBends()
    {
        AssertGeometry(Plains.Value);
        Assert.True(Curves(Plains.Value) >= 2, $"plains 1 takes {Curves(Plains.Value)} curves");
    }

    /// <summary>The line runs on through the border block to the grid's edge and meets its image at the mirror, square and level.</summary>
    [Fact]
    public void TheLineMeetsItsImageAtTheMirror()
    {
        AssertMirrors(Plains.Value);
        AssertMirrors(Desert.Value);
    }

    /// <summary>Each siding leaves the main line at a switch at both ends, its diverging rails drawn over the shared ballast.</summary>
    [Fact]
    public void EachSidingLeavesOnATurnout()
    {
        AssertTurnouts(Plains.Value);
        AssertTurnouts(Desert.Value);
    }

    /// <summary>No buried skirt shows through the 64 m ground's creases as a pale patch.</summary>
    [Fact]
    public void NoBuriedSkirtIsDrawn() => AssertNoBuriedSkirt(Desert.Value);

    /// <summary>No built point of the formation, its middle or either edge, stands in the sea or on the beach.</summary>
    [Fact]
    public void TheLineKeepsOutOfTheSea() => AssertDry(Enumerable.Range(8, 20).Select(seed => Solve("desert", seed, true)).First(g => g.Lines?.Rail != null));

    /// <summary>The line keeps its pin margin off every pinned site and passes through no large pad.</summary>
    [Fact]
    public void TheLineKeepsOffPinsAndPads()
    {
        AssertClear(SolvePinned("plains", 2));
        AssertPads(Plains.Value);
    }

    /// <summary>Outside a tunnel's span the drawn ground never stands over the formation, at its middle or either edge.</summary>
    [Fact]
    public void TheTrackIsNeverBuried()
    {
        AssertUnburied(Plains.Value);
        AssertUnburied(Desert.Value);
    }

    /// <summary>Every wash floor the line meets lies on a girder bridge or under a recorded viaduct.</summary>
    [Fact]
    public void EveryWashHasABridge() => AssertWashes(Plains.Value);

    /// <summary>A recorded viaduct is at least two of the kit's bays long and stands 25 m to the piers' reach over its
    /// lowest ground. The ground under its middle is the ground of the same world with no rail.</summary>
    [Fact]
    public void AViaductSpansDeepGroundAndLeavesIt()
    {
        Assert.NotEmpty(Desert.Value.Lines!.Rail!.Viaducts);
        AssertViaducts(Desert.Value, "desert", false);
    }

    /// <summary>The desert's tunnels (seed 44 inland, seed 17 on the coast) are built as the ridge-and-valley biome's are.
    /// Each holds whole segments and open mouths, with the hill closed behind each face and the track drawn up to it.</summary>
    [Theory]
    [Trait("Tier", "Release")]
    [InlineData(44, false)]
    [InlineData(17, true)]
    public void TheOpenRouteBuildsItsTunnels(int seed, bool coast)
    {
        var (g, ground) = GeneratedTunnelTests.Applied(seed, "desert", coast);
        Assert.Contains(g.Lines!.Rail!.Tunnels, s => s.Pieces != null);
        Assert.NotEmpty(GeneratedTunnelTests.Check(g, ground));
    }

    /// <summary>The short bores a hill too narrow or too short for a full one takes, on both routes, hold the same rules.</summary>
    [Theory]
    [Trait("Tier", "Release")]
    [InlineData("desert", 53, false, 12384f)]
    [InlineData("desert", 54, false, 2237f)]
    [InlineData("desert", 15, true, 11204f)]
    [InlineData("appalachia", 10, false, 7346f)]
    [InlineData("appalachia", 16, false, 7853f)]
    [InlineData("appalachia", 19, false, 10930f)]
    [InlineData("appalachia", 24, false, 9616f)]
    [InlineData("appalachia", 41, false, 13363f)]
    [InlineData("appalachia", 41, false, 19742f)]
    public void AShortBoreHolds(string biome, int seed, bool coast, float from)
    {
        var (g, ground) = GeneratedTunnelTests.Applied(seed, biome, coast);
        Assert.Contains(g.Lines!.Rail!.Tunnels, s => s.Pieces != null && MathF.Abs(s.From - from) < 1f);
        Assert.NotEmpty(GeneratedTunnelTests.Check(g, ground, s => MathF.Abs(s.From - from) < 1f));
    }

    /// <summary>Seeds 1 to 60 of the Plains, the desert, its coast and the ridge-and-valley biome: every viaduct span and
    /// tunnel stretch is built.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void NoSpanIsLeftUnbuilt()
    {
        foreach (var (biome, coast) in new[] { ("plains", false), ("desert", false), ("desert", true), ("appalachia", false) })
        {
            for (int seed = 1; seed <= 60; seed++)
            {
                var rail = Solve(biome, seed, coast).Lines?.Rail;
                var v = rail?.Viaducts.Where(s => s.Pieces == null).Cast<GeneratedRail.Span?>().FirstOrDefault();
                var t = rail?.Tunnels.Where(s => s.Pieces == null).Cast<GeneratedRail.Span?>().FirstOrDefault();
                Assert.True(v == null, $"{biome}{(coast ? " coast" : string.Empty)} {seed} viaduct at {v?.From:0} m is unbuilt");
                Assert.True(t == null, $"{biome}{(coast ? " coast" : string.Empty)} {seed} tunnel at {t?.From:0} m is unbuilt");
            }
        }
    }

    /// <summary>The open route's viaducts over seeds 1 to 60 of the Plains, the desert and its coast hold the ridge-and-valley
    /// biome's rules over dry ground. Whole bays stand on a straight, level span. Each foot is in the ground within the kit's
    /// bury limit. The track meets the deck at each abutment. A span on the border block's mirror runs on as its image.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheOpenRouteBuildsItsViaducts()
    {
        int built = 0;
        foreach (var (biome, coast) in new[] { ("plains", false), ("desert", false), ("desert", true) })
        {
            for (int seed = 1; seed <= 60; seed++)
            {
                var g = Solve(biome, seed, coast);
                if (g.Lines?.Rail?.Viaducts.Any(s => s.Pieces != null) == true)
                {
                    GeneratedViaductTests.Check(g);
                    built++;
                }
            }
        }
        Assert.True(built >= 20, $"{built} open-route worlds build a viaduct");
    }

    /// <summary>Two to four sidings of 200 to 400 m, each with its heading and side, on track never steeper than 0.2 %.</summary>
    [Fact]
    public void TheSidingsAreLevel()
    {
        AssertSidings(Plains.Value);
        AssertSidings(Desert.Value);
    }

    /// <summary>No ground candidate, pad or settlement of the catalogue stands on the formation or in a cutting.</summary>
    [Fact]
    public void SitesKeepOffTheEarthwork() => AssertSites(Plains.Value);

    /// <summary>A world that rolls no rail solves to the ground it had before the open route: no lines at all.</summary>
    [Fact]
    public void AnUnrailedWorldLaysNothing() => Assert.Null(Solve("plains", 6).Lines);

    /// <summary>About two worlds in three lay a rail, over seeds 1 to 60 of each biome inland.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void AboutTwoWorldsInThreeLayARail()
    {
        foreach (string biome in new[] { "plains", "desert" })
        {
            int railed = Enumerable.Range(1, 60).Count(seed => Solve(biome, seed).Lines?.Rail != null);
            Assert.InRange(railed, 34, 47);
        }
    }

    /// <summary>The same rules and the sites' over seeds 1 to 20 of the Plains, the desert and the desert's coast.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheRailHoldsOverManySeeds()
    {
        foreach (var (biome, coast) in new[] { ("plains", false), ("desert", false), ("desert", true) })
        {
            for (int seed = 1; seed <= 20; seed++)
            {
                var g = Solve(biome, seed, coast);
                if (g.Lines?.Rail == null)
                {
                    continue;
                }
                AssertGeometry(g);
                AssertDry(g);
                AssertPads(g);
                AssertUnburied(g);
                AssertWashes(g);
                AssertViaducts(g, biome, coast);
                AssertSidings(g);
                AssertSites(g);
                AssertMirrors(g);
            }
        }
    }

    /// <summary>Each end reaches the grid's edge. Where it crosses the border block's middle the line meets it square. It runs
    /// level over 128 m either side and goes on as its own mirror image.</summary>
    internal static void AssertMirrors(GeneratedWorld.Grid g)
    {
        var p = g.Lines!.Rail!.Line.Points;
        float middle = g.HalfExtent - (0.5f * g.BorderMetres);
        float Rim(Vector2 at) => Math.Max(MathF.Abs(at.X - g.Centre.X), MathF.Abs(at.Y - g.Centre.Y));
        foreach (bool first in new[] { true, false })
        {
            var end = first ? p[0] : p[^1];
            Assert.True(Rim(end.At) > g.HalfExtent - 40f, $"seed {g.Seed} line ends {g.HalfExtent - Rim(end.At):F0} m short of the grid's edge");
            var near = Enumerable.Range(8, p.Count - 16).Where(k => MathF.Abs(p[k].Along - end.Along) < 4000f).ToList();
            int m = near.MinBy(k => MathF.Abs(Rim(p[k].At) - middle));
            Assert.True(MathF.Abs(Rim(p[m].At) - middle) < 1f, $"seed {g.Seed} has no point on the mirror");
            var o = p[m].At - g.Centre;
            var axis = MathF.Abs(o.X) >= MathF.Abs(o.Y) ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
            for (int j = 1; j <= 8; j++)
            {
                var (a, b) = (p[m - j], p[m + j]);
                // Square at the mirror: a rounded fold's line turns square only as it reaches it, so its first step is judged.
                Assert.True(j > 1 || MathF.Abs((a.At - p[m].At).Normalized().Dot(axis)) > 0.9998f, $"seed {g.Seed} meets the mirror askew at {a.Along:F0} m");
                Assert.True(MathF.Abs(a.Water - p[m].Water) < 0.05f && MathF.Abs(b.Water - p[m].Water) < 0.05f, $"seed {g.Seed} not level at the mirror");
                var image = p[m].At + (p[m].At - a.At).Dot(axis) * axis + (a.At - p[m].At - ((a.At - p[m].At).Dot(axis) * axis));
                Assert.True(b.At.DistanceTo(image) < 0.5f, $"seed {g.Seed} image {b.At.DistanceTo(image):F2} m off at {b.Along:F0} m");
            }
        }
    }

    /// <summary>Within 6 m of each siding's switch, at both ends, the track draws its two diverging rails' steel.</summary>
    internal static void AssertTurnouts(GeneratedWorld.Grid g)
    {
        var rail = g.Lines!.Rail!;
        Assert.NotEmpty(rail.Sidings);
        var steel = GeneratedTrack.Build(g).Values.SelectMany(piece => piece.Vertices).Where(v => v.Part.X == 2f && v.Normal == Vector3.Up).ToList();
        foreach (var s in rail.Sidings)
        {
            foreach (float a in new[] { s.From, s.To })
            {
                var at = GeneratedLines.At(rail.Line, a).At;
                int count = steel.Count(v => new Vector2(v.Position.X, v.Position.Z).DistanceTo(at) < 6f);
                Assert.True(count >= 8, $"seed {g.Seed} siding at {s.From:F0} m has {count} rail corners at its switch at {a:F0} m");
            }
        }
    }

    /// <summary>No skirt triangle with every corner under the ground rises more than 0.25 m through it.</summary>
    internal static void AssertNoBuriedSkirt(GeneratedWorld.Grid g)
    {
        foreach (var piece in GeneratedTrack.Build(g).Values)
        {
            for (int k = 0; k < piece.Indices.Count; k += 3)
            {
                var v = Enumerable.Range(k, 3).Select(i => piece.Vertices[piece.Indices[i]]).ToList();
                if (v.All(q => q.Part.X == 1f) && v.All(q => q.Position.Y < g.HeightAt(q.Position.X, q.Position.Z)))
                {
                    // A buried triangle's face, sampled across it, stays under the ground.
                    for (int a = 0; a <= 6; a++)
                    {
                        for (int b = 0; a + b <= 6; b++)
                        {
                            var p = (v[0].Position * ((6 - a - b) / 6f)) + (v[1].Position * (a / 6f)) + (v[2].Position * (b / 6f));
                            Assert.True(p.Y < g.HeightAt(p.X, p.Z) + 0.25f, $"seed {g.Seed} buried skirt stands {p.Y - g.HeightAt(p.X, p.Z):F2} m through the ground at {p}");
                        }
                    }
                }
            }
        }
    }

    private static GeneratedWorld.Grid Solve(string biome, int seed, bool coast = false, IReadOnlyList<TileSolver.Pin>? pins = null) =>
        GeneratedWorld.Solve(Tiles(biome, BiomeProfile.Named(biome)!), seed, pins, coast)!;

    private static SeamTiles Tiles(string biome, BiomeProfile profile) =>
        SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, biome + ".json")), profile);

    // The first railed seed from `seed` on with a strike contract's pins.
    private static GeneratedWorld.Grid SolvePinned(string biome, int seed)
    {
        for (; ; seed++)
        {
            var strike = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, (ulong)seed);
            var g = Solve(biome, seed, false, GeneratedSites.PinsFor(strike, Tiles(biome, BiomeProfile.Named(biome)!), false));
            if (g.Lines?.Rail != null)
            {
                return g;
            }
        }
    }

    // The same world with no rail laid.
    private static GeneratedWorld.Grid Bare(GeneratedWorld.Grid g, string biome, bool coast)
    {
        var profile = BiomeProfile.Named(biome)!;
        profile = profile with { Lines = profile.Lines with { RailShare = 0 } };
        return GeneratedWorld.Solve(Tiles(biome, profile), g.Seed, null, coast)!;
    }

    private static void AssertGeometry(GeneratedWorld.Grid g)
    {
        var t = g.Profile.Lines;
        var p = g.Lines!.Rail!.Line.Points;
        for (int k = 1; k < p.Count; k++)
        {
            float grade = MathF.Abs(p[k].Water - p[k - 1].Water) / (p[k].Along - p[k - 1].Along);
            Assert.True(grade <= t.RailGrade + 1e-4f, $"seed {g.Seed} grade {grade:P2} at {p[k].Along:F0} m");
        }
        for (int k = 4; k + 4 < p.Count; k++)
        {
            float r = GeneratedRail.Radius(p[k - 4].At, p[k].At, p[k + 4].At);
            Assert.True(r >= t.RailRadius, $"seed {g.Seed} radius {r:F0} m at {p[k].Along:F0} m");
        }
        // Both ends lie near the inner square's rim, on opposite sides of the middle.
        float inner = g.HalfExtent - g.BorderMetres;
        var (a, b) = (p[0].At - g.Centre, p[^1].At - g.Centre);
        Assert.True(Math.Max(MathF.Abs(a.X), MathF.Abs(a.Y)) > inner - 300f && Math.Max(MathF.Abs(b.X), MathF.Abs(b.Y)) > inner - 300f, $"seed {g.Seed} ends inside the map");
        Assert.True(a.Dot(b) < 0f, $"seed {g.Seed} ends on one side");
    }

    private static void AssertDry(GeneratedWorld.Grid g)
    {
        var rail = g.Lines!.Rail!;
        foreach (var q in rail.Line.Points.Where(q => Built(rail, q.Along)))
        {
            var side = new Vector2(-q.Direction.Y, q.Direction.X) * rail.HalfWidth;
            foreach (var at in new[] { q.At, q.At + side, q.At - side })
            {
                Assert.True(g.HeightAt(at.X, at.Y) > g.Profile.BeachTop, $"seed {g.Seed} bed at {g.HeightAt(at.X, at.Y):F1} m at {q.Along:F0} m");
            }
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
                float dx = Math.Max(Math.Max(box.Position.X - p.At.X, p.At.X - box.End.X), 0f), dz = Math.Max(Math.Max(box.Position.Y - p.At.Y, p.At.Y - box.End.Y), 0f);
                Assert.True(MathF.Sqrt((dx * dx) + (dz * dz)) >= g.Profile.Lines.PinMargin + rail.HalfWidth, $"seed {g.Seed} rail passes near a pin at {p.Along:F0} m");
            }
        }
    }

    private static void AssertPads(GeneratedWorld.Grid g)
    {
        var rail = g.Lines!.Rail!;
        foreach (var pad in g.Pads.Where(p => p.Size == GeneratedWorld.PadSize.Large))
        {
            Assert.False(rail.Near(pad.Position.X, pad.Position.Z, pad.Radius), $"seed {g.Seed} large pad on the rail's earthwork");
        }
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

    private static void AssertWashes(GeneratedWorld.Grid g)
    {
        var rail = g.Lines!.Rail!;
        foreach (var q in rail.Line.Points.Where(q => g.Bed(q.At.X, q.At.Y) > RailRoute.WashBed))
        {
            Assert.False(Built(rail, q.Along), $"seed {g.Seed} line crosses a wash floor off a bridge at {q.Along:F0} m");
        }
    }

    private static void AssertViaducts(GeneratedWorld.Grid g, string biome, bool coast)
    {
        var rail = g.Lines!.Rail!;
        if (rail.Viaducts.Count == 0)
        {
            return;
        }
        var bare = Bare(g, biome, coast);
        foreach (var v in rail.Viaducts)
        {
            Assert.True(v.To - v.From >= (2f * SetPieceKit.Pitch) + (2f * SetPieceKit.AbutmentBack), $"seed {g.Seed} viaduct {v.To - v.From:F0} m");
            Assert.InRange(MathF.Max(v.Start.Y, v.End.Y) - v.Water, 25f, RailRoute.SpanMost);
            Assert.True(v.Width > 0f, $"seed {g.Seed} viaduct records no deep run");
            // The ground round an abutment's foot is lifted through the 64 m quads it stands in, so a short span keeps less.
            float keep = MathF.Max(0.25f * (v.To - v.From), SetPieceKit.AbutmentBack + 64f);
            foreach (var q in rail.Line.Points.Where(q => q.Along > v.From + keep && q.Along < v.To - keep))
            {
                Assert.True(MathF.Abs(g.HeightAt(q.At.X, q.At.Y) - bare.HeightAt(q.At.X, q.At.Y)) < 0.01f, $"seed {g.Seed} ground moved under a viaduct at {q.Along:F0} m");
            }
        }
    }

    private static void AssertSidings(GeneratedWorld.Grid g)
    {
        var t = g.Profile.Lines;
        var rail = g.Lines!.Rail!;
        Assert.InRange(rail.Sidings.Count, t.SidingsMin, t.SidingsMax);
        foreach (var s in rail.Sidings)
        {
            Assert.InRange(s.Length, t.SidingMin, t.SidingMax);
            Assert.True(float.IsFinite(s.Heading) && Math.Abs(s.Side) == 1, $"seed {g.Seed} siding at {s.From:F0} m");
            var run = rail.Line.Points.Where(q => q.Along >= s.From && q.Along <= s.To).ToList();
            Assert.True(run.Zip(run.Skip(1), (a, b) => MathF.Abs(b.Water - a.Water) / (b.Along - a.Along)).All(d => d < 0.002f), $"seed {g.Seed} siding at {s.From:F0} m is not level");
        }
    }

    private static void AssertSites(GeneratedWorld.Grid g)
    {
        var rail = g.Lines!.Rail!;
        var catalogue = GeneratedSites.From(g);
        Assert.All(catalogue.GroundCandidates, c => Assert.False(rail.Near(c.X, c.Z, 0f), $"seed {g.Seed} ground site on the earthwork at {c.X:F0},{c.Z:F0}"));
        Assert.All(catalogue.Pads, p => Assert.False(rail.Near(p.Position.X, p.Position.Z, p.Radius), $"seed {g.Seed} pad on the earthwork at {p.Position.X:F0},{p.Position.Z:F0}"));
        Assert.All(catalogue.Settlements, s => Assert.False(rail.Near(s.Position.X, s.Position.Z, 0f), $"seed {g.Seed} settlement on the earthwork at {s.Position.X:F0},{s.Position.Z:F0}"));
    }

    private static bool Built(GeneratedRail rail, float along) => !rail.Unbuilt(along) && !rail.Bridges.Any(b => along >= b.From && along <= b.To);

    // The curves inside the map's inner square: runs of points over 100 m long bending tighter than 20 km.
    private static int Curves(GeneratedWorld.Grid g)
    {
        var p = g.Lines!.Rail!.Line.Points;
        float inner = g.HalfExtent - g.BorderMetres;
        int curves = 0, run = 0;
        for (int k = 4; k + 4 < p.Count; k++)
        {
            var o = p[k].At - g.Centre;
            bool bent = Math.Max(MathF.Abs(o.X), MathF.Abs(o.Y)) < inner && GeneratedRail.Radius(p[k - 4].At, p[k].At, p[k + 4].At) < 20000f;
            run = bent ? run + 1 : 0;
            curves += run == 7 ? 1 : 0;
        }
        return curves;
    }
}
