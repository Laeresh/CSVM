using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The rail's viaducts (<see cref="GeneratedRail.Viaducts"/>, built from <see cref="SetPieceKit.Viaduct"/>) on solved
/// appalachia worlds. Whole bays stand on a straight, level span, and the track meets the deck without a step. Each foot
/// stands in the ground within the kit's bury limit, and nothing else stands in the footprint. Engine-free.</summary>
public class GeneratedViaductTests
{
    // The largest plane's span and height, metres (the Balmoral, read from its flight model's box).
    private const float PlaneSpan = 27.2f, PlaneHeight = 9.37f, ArchRadius = 20f;

    // Metres from a deck's end to the back of its abutment's body, where the stone stands at the formation.
    private const float AbutmentBody = 16f;

    private readonly ITestOutputHelper _out;

    public GeneratedViaductTests(ITestOutputHelper output) => _out = output;

    /// <summary>Seed 1's viaduct holds the rules.</summary>
    [Fact]
    [Trait("Tier", "Quick")]
    public void TheViaductHolds() => _out.WriteLine(Check(ParallelRidgesTests.SeedOne.Value));
    /// <summary>Seeds 13 to 40 each bridge the river on a viaduct that holds the rules; <see cref="AppalachiaSweepTests"/>
    /// holds seeds 1 to 12 on the worlds it solves. It reports the arch openings over the water and how far the abutments
    /// stand off it.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void ViaductsHoldOverSeeds()
    {
        int carried = 0;
        foreach (int seed in Enumerable.Range(13, 28))
        {
            var g = ParallelRidgesTests.Solve(seed);
            _out.WriteLine(Check(g));
            carried += g.Lines!.Rail!.Viaducts.Any(s => s.Pieces != null && Carries(g, s)) ? 1 : 0;
        }
        Assert.Equal(28, carried);
    }

    /// <summary>The rules over each built viaduct <paramref name="which"/> takes, every one on the grid by default. Over dry
    /// ground there are no water rules. A span ending on the border block's mirror has no abutment there. Its whole bays
    /// run on to the mirror, where its image carries the deck on.</summary>
    internal static string Check(GeneratedWorld.Grid g, Func<GeneratedRail.Span, bool>? which = null)
    {
        var lines = g.Lines!;
        var rail = lines.Rail!;
        var river = lines.River;
        var forest = ForestCover.Of(g);
        float lineEnd = rail.Line.Points[^1].Along;
        var built = rail.Viaducts.Where(s => s.Pieces != null && s.From >= 0f && s.To <= lineEnd && (which?.Invoke(s) ?? true)).ToList();
        var tris = GeneratedTrack.Build(g).Values.SelectMany(piece => Enumerable.Range(0, piece.Indices.Count / 3)
            .Select(k => (A: piece.Vertices[piece.Indices[3 * k]].Position, B: piece.Vertices[piece.Indices[(3 * k) + 1]].Position, C: piece.Vertices[piece.Indices[(3 * k) + 2]].Position))).ToList();
        Assert.True(built.Count >= 1, $"seed {g.Seed}: no viaduct");
        var report = new List<string>();
        foreach (var s in built)
        {
            string at = $"seed {g.Seed} viaduct at {s.From:0} m";
            var pieces = s.Pieces!;
            float length = s.To - s.From, datum = s.Start.Y;
            var start = new Vector2(s.Start.X, s.Start.Z);
            var dir = (new Vector2(s.End.X, s.End.Z) - start).Normalized();
            Vector2 On(float along) => start + (dir * along);

            // Whole bays from abutment to abutment, the deck from wing wall end to wing wall end. An end on the mirror takes
            // the bays on to within half a bay of it.
            bool first = s.Abutted(true), last = s.Abutted(false);
            Assert.True(first || last, $"{at}: no abutment");
            var abutments = pieces.Where(p => p.Model == "viaduct_abutment").Select(p => p.Along).OrderBy(a => a).ToArray();
            Assert.Equal((first ? 1 : 0) + (last ? 1 : 0), abutments.Length);
            var bayAt = pieces.Where(p => p.Model == "viaduct_bay").Select(p => p.Along).OrderBy(a => a).ToArray();
            int bays = bayAt.Length;
            float line0 = first ? SetPieceKit.AbutmentBack : bayAt[0] - (0.5f * SetPieceKit.Pitch);
            Assert.Equal(Enumerable.Range(0, bays).Select(j => line0 + ((j + 0.5f) * SetPieceKit.Pitch)), bayAt, new Near(0.01f));
            Assert.True(last ? MathF.Abs(line0 + (bays * SetPieceKit.Pitch) - (length - SetPieceKit.AbutmentBack)) < 0.01f : line0 + (bays * SetPieceKit.Pitch) >= length - (0.5f * SetPieceKit.Pitch) - 0.01f, $"{at}: the bays stop short of the deck's end");
            Assert.True(first || line0 <= (0.5f * SetPieceKit.Pitch) + 0.01f, $"{at}: the bays start short of the mirror");
            Assert.Equal(datum, s.End.Y);

            // The line runs straight and level over it and meets its ends within the grade, so the deck has no step.
            foreach (var q in rail.Line.Points.Where(q => q.Along >= s.From && q.Along <= s.To))
            {
                Assert.True(MathF.Abs(q.Water - datum) < 0.01f, $"{at}: the formation leaves the deck's level at {q.Along:0} m");
                var o = q.At - start;
                Assert.True(MathF.Abs(o.Cross(dir)) < 0.05f, $"{at}: the line leaves the deck's straight by {o.Cross(dir):0.00} m");
            }
            foreach (float a in new[] { s.From, s.To })
            {
                Assert.Equal(datum, GeneratedLines.At(rail.Line, a).Water, 0.01f);
                float beyond = GeneratedLines.At(rail.Line, a == s.From ? a - 16f : a + 16f).Water;
                Assert.True(MathF.Abs(beyond - datum) <= (g.Profile.Lines.RailGrade * 16f) + 0.01f, $"{at}: a step of {beyond - datum:0.00} m at the deck's end");
            }

            // Every pier line's foot stands in the ground, never more than MaxBury over the springing.
            float Ground(float along) => g.HeightAt(On(along).X, On(along).Y);
            var feet = new List<string>();
            for (int k = 0; k <= bays; k++)
            {
                float a = line0 + (k * SetPieceKit.Pitch), ground = Ground(a);
                var piers = pieces.Where(p => p.Model.StartsWith("viaduct_pier_", StringComparison.Ordinal) && MathF.Abs(p.Along - a) < 0.1f).ToList();
                // A pier line on the mirror or past it stands in the span it is mirrored from.
                if (((k == 0 && !first) || (k == bays && !last)) && (piers.Count == 0 || a < -0.01f || a > length + 0.01f))
                {
                    continue;
                }
                float pier = (k == 0 && first) || (k == bays && last) ? SetPieceKit.AbutmentDepth - SetPieceKit.Spring
                    : piers.Select(p => float.Parse(p.Model["viaduct_pier_".Length..], System.Globalization.CultureInfo.InvariantCulture)).DefaultIfEmpty(0f).Single();
                float springing = datum - SetPieceKit.Spring;
                Assert.True(ground >= springing - pier - 0.5f, $"{at}: pier line {k} floats {springing - pier - ground:0.0} m over the ground (formation {datum:0.0}, ground {ground:0.0})");
                Assert.True(ground <= springing + SetPieceKit.MaxBury + 0.01f, $"{at}: pier line {k}'s arch feet buried {ground - springing:0.0} m");
                feet.Add($"{ground - springing:0}");
            }

            // Nothing else in the footprint: no tree, plot, other model or creek bridge within 12 m of the deck's middle.
            for (float a = 0f; a <= length; a += 8f)
            {
                for (float across = -12f; across <= 12f; across += 6f)
                {
                    var q = On(a) + (new Vector2(-dir.Y, dir.X) * across);
                    Assert.True(forest == null || forest.DensityAt(q.X, q.Y) == 0f, $"{at}: forest at {a:0} m, {across:0} m across");
                    Assert.True(g.PlotAt(q.X, q.Y) == null, $"{at}: a plot at {a:0} m, {across:0} m across");
                }
            }
            var own = new HashSet<string>(pieces.Select(p => p.Model));
            foreach (var o in g.Objects.Where(o => !own.Contains(o.Name)))
            {
                var d = new Vector2(o.Position.X, o.Position.Z) - start;
                float along = d.Dot(dir), across = MathF.Abs(d.Cross(dir));
                Assert.False(along > -o.Radius && along < length + o.Radius && across < 12f + o.Radius, $"{at}: {o.Name} stands in the footprint");
            }
            Assert.DoesNotContain(rail.Bridges, b => b.To > s.From && b.From < s.To);

            // No track in the air. From the abutment's back to 150 m out, the drawn track or earth lies within 0.3 m of the formation.
            // It is read over the middle every 4 m.
            var near = tris.Where(t => new[] { t.A, t.B, t.C }.Any(v => (new Vector2(v.X, v.Z) - On(0.5f * length)).Length() < length + 400f)).ToList();
            foreach (var (deckEnd, inward) in new[] { (s.From, 1f), (s.To, -1f) }.Where(e => s.Abutted(e.Item2 > 0f)))
            {
                for (float e = AbutmentBody; e >= -150f; e -= 4f)
                {
                    float a = deckEnd + (inward * e);
                    if (rail.Tunnels.Any(t => t.Pieces != null && a > t.From && a < t.To))
                    {
                        continue; // a bore beside the span draws no ground under its track
                    }
                    var p = GeneratedLines.At(rail.Line, a);
                    float drawn = Drawn(near, p.At);
                    Assert.True(drawn >= p.Water - 0.3f, $"{at}: the track at {a:0} m ({e:0} m into the span) stands {p.Water - drawn:0.0} m over what is drawn under it");
                }
            }

            if (river == null)
            {
                report.Add($"seed {g.Seed}: ({s.Start.X:0},{s.Start.Y:0},{s.Start.Z:0}) to ({s.End.X:0},{s.End.Z:0}), {length:0} m, {bays} bays, {abutments.Length} abutments, formation {datum - s.Water:0.0} m over the lowest ground, feet over the springing {string.Join(" ", feet)}");
                continue;
            }

            // No earth over the river. Each drawn point under the formation near the deck lies under the level of any river water there.
            // A triangle's corners and middle are read.
            foreach (var t in near)
            {
                foreach (var v in new[] { t.A, t.B, t.C, (t.A + t.B + t.C) / 3f })
                {
                    if (v.Y > datum - 0.5f || (new Vector2(v.X, v.Z) - On(0.5f * length)).Length() > (0.5f * length) + 250f
                        || lines.NearestOn(river, v.X, v.Z) is not { } r || r.Distance > 0.5f * r.Point.Width)
                        continue;
                    Assert.True(v.Y <= r.Point.Water + 0.05f, $"{at}: earth at ({v.X:0},{v.Z:0}), {(new Vector2(v.X, v.Z) - start).Dot(dir):0} m along a {length:0} m deck and {(new Vector2(v.X, v.Z) - start).Cross(dir):0} m across, height {v.Y:0.0}, stands {v.Y - r.Point.Water:0.0} m over the river's water (formation {datum - r.Point.Water:0.0} m over it)");
                }
            }

            // No ground over the river either, read every 4 m within 250 m of the deck's ends.
            var mid = On(0.5f * length);
            (float Over, string Where) worst = (0.05f, "");
            for (float x = -(0.5f * length) - 250f; x <= (0.5f * length) + 250f; x += 4f)
            {
                for (float z = -(0.5f * length) - 250f; z <= (0.5f * length) + 250f; z += 4f)
                {
                    var q = mid + new Vector2(x, z);
                    if (lines.NearestOn(river, q.X, q.Y) is not { } r || r.Distance > 0.5f * r.Point.Width)
                        continue;
                    float over = g.HeightAt(q.X, q.Y) - r.Point.Water;
                    if (over > worst.Over)
                        worst = (over, $"({q.X:0},{q.Y:0}), {(q - start).Dot(dir):0} m along a {length:0} m deck and {(q - start).Cross(dir):0} m across");
                }
            }
            Assert.True(worst.Where.Length == 0, $"{at}: ground at {worst.Where} stands {worst.Over:0.0} m over the river's water");

            // The arches over the water: the margin a side for the largest plane resting on the water, and the abutments' distance off it.
            float Dry(float along) => lines.NearestOn(river, On(along).X, On(along).Y) is { } r ? r.Distance - (0.5f * r.Point.Width) : float.MaxValue;
            var wet = Enumerable.Range(0, bays).Where(j => Dry(abutments[0] + ((j + 0.5f) * SetPieceKit.Pitch)) < 0f).ToList();
            float springOver = datum - SetPieceKit.Spring - s.Water;
            float top = MathF.Max(PlaneHeight - springOver, 0f);
            float side = (2f * MathF.Sqrt((ArchRadius * ArchRadius) - (top * top)) - PlaneSpan) / 2f;
            Assert.True(side > 3f, $"{at}: the largest plane passes an arch with {side:0.0} m a side");
            int inWater = Enumerable.Range(0, bays + 1).Count(k => Dry(abutments[0] + (k * SetPieceKit.Pitch)) < 0f);
            var middle = On(0.5f * length);
            float skew = Mathf.RadToDeg(MathF.Abs(MathF.Asin(Math.Clamp(lines.NearestOn(river, middle.X, middle.Y)!.Value.Point.Direction.Cross(dir), -1f, 1f))));
            report.Add($"seed {g.Seed}: ({s.Start.X:0},{s.Start.Y:0},{s.Start.Z:0}) to ({s.End.X:0},{s.End.Z:0}) water {s.Water:0.0}, {skew:0} deg to the river, {length:0} m, {bays} bays, formation {datum - s.Water:0.0} m over the water, {wet.Count} arches over water"
                + $" passing the Balmoral with {side:0.0} m a side, {inWater} of {bays + 1} pier lines in the water,"
                + $" abutments {Dry(abutments[0]):0}/{Dry(abutments[1]):0} m off it, feet over the springing {string.Join(" ", feet)}");
        }
        return string.Join("\n", report);
    }

    // Whether both abutments of the viaduct stand off the river's water.
    internal static bool Carries(GeneratedWorld.Grid g, GeneratedRail.Span s) =>
        new[] { s.Start, s.End }.All(e => g.Lines!.NearestOn(g.Lines.River!, e.X, e.Z) is not { } r || r.Distance > 0.5f * r.Point.Width);

    // The highest drawn triangle over a world point, or minus infinity where none is.
    private static float Drawn(List<(Vector3 A, Vector3 B, Vector3 C)> tris, Vector2 p)
    {
        float best = float.NegativeInfinity;
        foreach (var (a, b, c) in tris)
        {
            float d = ((b.Z - c.Z) * (a.X - c.X)) + ((c.X - b.X) * (a.Z - c.Z));
            if (MathF.Abs(d) < 1e-6f)
                continue;
            float u = (((b.Z - c.Z) * (p.X - c.X)) + ((c.X - b.X) * (p.Y - c.Z))) / d;
            float v = (((c.Z - a.Z) * (p.X - c.X)) + ((a.X - c.X) * (p.Y - c.Z))) / d;
            if (u >= -1e-4f && v >= -1e-4f && u + v <= 1.0001f)
                best = MathF.Max(best, (u * a.Y) + (v * b.Y) + ((1f - u - v) * c.Y));
        }
        return best;
    }

    private sealed class Near(float tolerance) : IEqualityComparer<float>
    {
        public bool Equals(float a, float b) => MathF.Abs(a - b) <= tolerance;

        public int GetHashCode(float v) => 0;
    }
}
