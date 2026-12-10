using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The rail's built tunnels (<see cref="GeneratedRail.Tunnels"/>, built from <see cref="SetPieceKit.Tunnel"/>) on
/// applied appalachia worlds; the open route's are checked in GeneratedOpenRailTests. The bore is whole lining segments, and no drawn ground stands in it or in front of a mouth.
/// The ground over its middle stays drawn, and nothing is placed in a portal's cutting. At a mouth the track bed lies on
/// the cutting's floor, which meets the portal's, and the drawn track runs up to each face. Engine-free.</summary>
public class GeneratedTunnelTests
{
    // The largest plane's span and height, metres (the Balmoral, read from its flight model's box).
    private const float PlaneSpan = 27.2f, PlaneHeight = 9.37f;

    private readonly ITestOutputHelper _out;

    public GeneratedTunnelTests(ITestOutputHelper output) => _out = output;

    /// <summary>Seed 1's and seed 27's tunnels hold the rules.</summary>
    [Theory]
    [Trait("Tier", "Release")]
    [InlineData(1)]
    [InlineData(27)]
    public void TheTunnelHolds(int seed)
    {
        var (g, ground) = Applied(seed);
        Assert.Contains(g.Lines!.Rail!.Tunnels, s => s.Pieces != null);
        _out.WriteLine(Check(g, ground));
    }

    /// <summary>Seeds 1 to 40: about two in three build a tunnel, and every built one holds the rules. It reports each
    /// one's length and the Balmoral's clearance in the bore.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TunnelsHoldOverSeeds()
    {
        int built = 0, unbuilt = 0;
        foreach (int seed in Enumerable.Range(1, 40))
        {
            var (g, ground) = Applied(seed);
            var rail = g.Lines?.Rail;
            if (rail == null)
            {
                continue;
            }
            built += rail.Tunnels.Any(s => s.Pieces != null) ? 1 : 0;
            unbuilt += rail.Tunnels.Count(s => s.Pieces == null);
            _out.WriteLine(Check(g, ground));
        }
        _out.WriteLine($"{built} of 40 seeds build a tunnel, {unbuilt} stretches left unbuilt");
        Assert.InRange(built, 20, 34);
    }

    // A biome's world, appalachia unless named, applied over the hand-built one, with its new ground's triangles.
    internal static (GeneratedWorld.Grid, List<Vector3[]>) Applied(int seed, string biome = "appalachia", bool coast = false)
    {
        var gz = GeneratedWorldTests.HandBuiltWorld(out _, out _, out _);
        int before = gz.Meshes.Count;
        var profile = biome == "appalachia" ? ParallelRidgesTests.Profile : BiomeProfile.Named(biome)!;
        GeneratedWorld.Apply(gz, seed, SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, biome + ".json")), profile), coast: coast);
        var triangles = new List<Vector3[]>();
        foreach (var mesh in gz.Meshes.Skip(before))
        {
            foreach (var p in mesh.Polygons.Where(p => p.VertexIndices.Count >= 3))
            {
                for (int k = 1; k + 1 < p.VertexIndices.Count; k++)
                {
                    triangles.Add(new[] { mesh.Vertices[p.VertexIndices[0]], mesh.Vertices[p.VertexIndices[k]], mesh.Vertices[p.VertexIndices[k + 1]] });
                }
            }
        }
        return (gz.Generated!, triangles);
    }

    internal static string Check(GeneratedWorld.Grid g, List<Vector3[]> ground, Func<GeneratedRail.Span, bool>? which = null)
    {
        var rail = g.Lines!.Rail!;
        var (half, wall, rise) = SetPieceKit.Bore(false);
        var report = new List<string>();
        // The border block's images fold onto these, so the inner square's tunnels are checked.
        foreach (var s in rail.Tunnels.Where(s => s.Pieces != null && rail.Nearest(s.Start.X, s.Start.Z, 1f) is { } e && MathF.Abs(e.Point.Along - s.From) < 1f && (which?.Invoke(s) ?? true)))
        {
            string at = $"seed {g.Seed} tunnel at {s.From:0} m";
            float length = s.To - s.From;
            Assert.Equal(0f, (length - (2f * SetPieceKit.PortalDepth)) % SetPieceKit.Segment, 0.01f);
            Assert.Equal(2, s.Pieces!.Count(p => p.Model == "tunnel_portal"));
            float lined = s.Pieces!.Where(p => p.Model.StartsWith("tunnel_lining", StringComparison.Ordinal))
                .Sum(p => p.Model.Contains("_mouth", StringComparison.Ordinal) ? 2f * SetPieceKit.Segment : SetPieceKit.Segment);
            Assert.Equal(length - (2f * SetPieceKit.PortalDepth), lined, 0.01f);
            float worst = Joints(rail, s, at, half, wall + rise);

            // No drawn ground in the bore, from floor to crown, nor in front of a mouth over the cutting's floor.
            var near = ground.Where(t => t.Any(v => rail.Nearest(v.X, v.Z, 200f) is { } n && n.Point.Along > s.From - 80f && n.Point.Along < s.To + 80f)).ToList();
            foreach (var t in near)
            {
                for (int i = 0; i <= 6; i++)
                {
                    for (int j = 0; i + j <= 6; j++)
                    {
                        var v = t[0] + ((t[1] - t[0]) * i / 6f) + ((t[2] - t[0]) * j / 6f);
                        if (rail.Nearest(v.X, v.Z, half) is not { } n)
                        {
                            continue;
                        }
                        float over = v.Y - n.Point.Water, along = n.Point.Along;
                        bool inBore = along > s.From && along < s.To && over > 0.5f && over < wall + rise;
                        bool inMouth = (along > s.From - 30f && along <= s.From) || (along >= s.To && along < s.To + 30f);
                        Assert.False(inBore, $"{at}: ground {over:0.0} m over the formation in the bore at {along - s.From:0} m of {length:0}, {n.Distance:0.0} m across");
                        Assert.False(inMouth && over > 0.5f, $"{at}: ground {over:0.0} m over the formation before a mouth, {along:0} m");
                    }
                }
            }

            // The ridge stays closed over the bore away from its portals: ground is drawn there, over the crown.
            for (float a = s.From + 48f; a < s.To - 48f; a += 32f)
            {
                var q = GeneratedLines.At(rail.Line, a);
                bool drawn = near.Any(t => Over(t, q.At) is { } y && y > q.Water + wall + rise);
                Assert.True(drawn, $"{at}: no ground drawn over the bore at {a - s.From:0} m");
            }

            // Nothing placed in a cutting; the portal's cut ends within its reach.
            // Every tunnel's own pieces stand at its faces; a neighbouring bore's are not this one's fault. A viaduct's stand on
            // the line itself, which runs on into the cutting.
            foreach (var o in g.Objects.Where(o => !rail.Tunnels.Any(t => t.Pieces != null && t.Pieces.Any(p => p.Model == o.Name))
                && !(SetPieceKit.IsWork(o.Name) && rail.Viaducts.Any(v => v.Pieces != null && v.Pieces.Any(p => p.Model == o.Name)))))
            {
                Assert.False(rail.OnBed(o.Position.X, o.Position.Z) && rail.Faces.Any(f => f.At.DistanceTo(new Vector2(o.Position.X, o.Position.Z)) < 120f),
                    $"{at}: {o.Name} stands in a portal's cutting");
            }
            var forest = ForestCover.Of(g);
            foreach (var f in rail.Faces)
            {
                for (float back = 0f; back <= 64f; back += 8f)
                {
                    for (float across = -40f; across <= 40f; across += 8f)
                    {
                        var q = f.At - (f.In * back) + (new Vector2(-f.In.Y, f.In.X) * across);
                        Assert.True((forest?.DensityAt(q.X, q.Y) ?? 0f) == 0f, $"{at}: forest {back:0} m before a face, {across:0} m across");
                    }
                }
                var far = f.At - (f.In * 300f);
                Assert.Equal(g.HeightAt(far.X, far.Y), rail.PortalGround(far.X, far.Y, g.HeightAt(far.X, far.Y)));
            }
            Mouths(g, rail, s, at, near);
            float clear = half - (0.5f * PlaneSpan);
            report.Add($"{at}: {length:0} m, {(length - 32f) / 24f:0} segments, the Balmoral {clear:0.0} m a side and {wall + rise - PlaneHeight:0.0} m under the crown, joints within {worst:0.00} m; faces at "
                + $"({s.Start.X:0},{s.Start.Y:0},{s.Start.Z:0}) and ({s.End.X:0},{s.End.Y:0},{s.End.Z:0}), headings {s.StartHeading:0} and {s.EndHeading:0}");
        }
        return string.Join("\n", report);
    }

    // At each mouth the drawn track bed lies on the cutting's floor and the floor meets the portal's. No vertex of the
    // track's skirts stands over the drawn floor. The floor is read short of its open end by an 8 m cell's diagonal, as a
    // cell there leans to the ground past it. The ground just before the face lies within 0.1 m under the portal's floor.
    private static void Mouths(GeneratedWorld.Grid g, GeneratedRail rail, GeneratedRail.Span s, string at, List<Vector3[]> near)
    {
        var portals = rail.BoreOf(s).Where(o => o.Name.StartsWith("tunnel_portal", StringComparison.Ordinal)).Select(o => o.Position).ToList();
        // The skirts' vertices, Part (1, 0): a skirt's first column is the formation's edge.
        var vertices = GeneratedTrack.Build(g).Values.SelectMany(p => p.Vertices).ToList();
        var track = vertices.Where(v => v.Part.X == 1f).Select(v => v.Position).ToList();
        foreach (var f in rail.Faces.Where(f => portals.Any(p => new Vector2(p.X, p.Z).DistanceTo(f.At) < 1f)))
        {
            var portal = portals.First(p => new Vector2(p.X, p.Z).DistanceTo(f.At) < 1f);
            // The drawn track runs up to the face, so the bore leaves no gap in the line.
            Assert.True(vertices.Any(v => v.Part.X == 0f && new Vector2(v.Position.X, v.Position.Z).DistanceTo(f.At) < rail.HalfWidth + 0.5f), $"{at}: no track drawn at a face");
            var mouth = near.Where(t => t.Any(v => new Vector2(v.X, v.Z).DistanceTo(f.At) < 120f)).ToList();
            float? Ground(Vector2 q) => mouth.Select(t => Over(t, q)).FirstOrDefault(y => y != null);
            var front = f.At - (f.In * 0.5f);
            Assert.True(Ground(front) is { } floor && floor <= portal.Y + 0.01f && floor >= portal.Y - 0.1f,
                $"{at}: the cutting's floor stands at {Ground(front):0.00} m before a face whose portal's floor is at {portal.Y:0.00} m");
            foreach (var v in track)
            {
                var d = new Vector2(v.X, v.Z) - f.At;
                float along = d.Dot(f.In), across = MathF.Abs(d.Cross(f.In));
                if (along < -52f || along > 0.5f || across > 40f || Ground(new Vector2(v.X, v.Z)) is not { } y)
                {
                    continue;
                }
                Assert.True(v.Y <= y + 0.1f, $"{at}: the track bed stands {v.Y - y:0.00} m over the cutting's floor, {-along:0} m before a face and {across:0.0} m across");
            }
        }
    }

    // Every joint between neighbouring bore pieces. Each piece's floor edges and crown there meet the other's within 2 cm up
    // and 5 cm across, at its end or inside it. Returns the largest gap along the bore, metres.
    private static float Joints(GeneratedRail rail, GeneratedRail.Span s, string at, float half, float crown)
    {
        var pieces = s.Pieces!.Where(p => SetPieceKit.LengthOf(p.Model) > 0f).Zip(rail.BoreOf(s))
            .OrderBy(q => q.First.Heading == 180f ? q.First.Along - SetPieceKit.LengthOf(q.First.Model) : q.First.Along).ToList();
        float worst = 0f;
        for (int k = 0; k + 1 < pieces.Count; k++)
        {
            foreach (var (from, to, fromHigh) in new[] { (pieces[k], pieces[k + 1], true), (pieces[k + 1], pieces[k], false) })
            {
                float lf = SetPieceKit.LengthOf(from.First.Model), lt = SetPieceKit.LengthOf(to.First.Model);
                // The end of `from` facing `to`, in its own frame: its high end looking up the span, else its low end.
                float x = (from.First.Heading == 180f) != fromHigh ? lf : 0f;
                bool atZero = (to.First.Heading != 180f) == fromHigh;
                var inTo = to.Second.OriginTransform.AffineInverse() * from.Second.OriginTransform;
                var (xa, xb) = (from.Second.OriginTransform.Basis.X, to.Second.OriginTransform.Basis.X);
                float turn = MathF.Abs(MathF.Sin(new Vector2(xa.X, xa.Z).AngleTo(new Vector2(xb.X, xb.Z))));
                // Where the grade changes at the joint, as at a portal on a vertical curve, the steeper floor sets the step.
                float grade = Math.Max(MathF.Abs(MathF.Tan(Mathf.DegToRad(to.Second.Pitch))), MathF.Abs(MathF.Tan(Mathf.DegToRad(from.Second.Pitch))));
                foreach (var (y, z) in new[] { (0f, half), (0f, -half), (crown, 0f) })
                {
                    var q = inTo * new Vector3(x, y, z);
                    float beyond = atZero ? -q.X : q.X - lt;
                    worst = Math.Max(worst, beyond);
                    string where = $"{at}: the joint after {pieces[k].First.Model} at {pieces[k].First.Along:0} m, corner ({y:0},{z:0})";
                    Assert.True(beyond <= 0.05f, $"{where} stops {beyond:0.00} m short");
                    // Planar floors on one grade but turned apart cross at the line. An edge z out differs by grade, z and the turn's sine.
                    Assert.True(MathF.Abs(q.Y - y) <= 0.02f + (0.01f * Math.Max(0f, -beyond)) + (grade * MathF.Abs(z) * turn), $"{where} steps {q.Y - y:0.000} m");
                    // A corner outside the other's wall is hidden behind it. Inside a turn it stands in by the turn over its reach and offset.
                    float lean = (MathF.Abs(z) * (1f - MathF.Sqrt(1f - (turn * turn)))) + (Math.Max(0f, -beyond) * turn);
                    Assert.True(MathF.Abs(z) - MathF.Abs(q.Z) <= 0.05f + lean, $"{where} stands {MathF.Abs(z) - MathF.Abs(q.Z):0.000} m into the bore");
                }
            }
        }
        return worst;
    }

    // The height of triangle t over a ground point, null where the point lies outside it.
    private static float? Over(Vector3[] t, Vector2 p)
    {
        Vector2 a = new(t[0].X, t[0].Z), b = new(t[1].X, t[1].Z), c = new(t[2].X, t[2].Z);
        float d = (b - a).Cross(c - a);
        if (MathF.Abs(d) < 1e-6f)
        {
            return null;
        }
        float u = (p - a).Cross(c - a) / d, v = (b - a).Cross(p - a) / d;
        return u < -1e-4f || v < -1e-4f || u + v > 1.0001f ? null : t[0].Y + (u * (t[1].Y - t[0].Y)) + (v * (t[2].Y - t[0].Y));
    }
}
