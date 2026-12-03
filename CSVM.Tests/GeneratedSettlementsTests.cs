using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Settlements on the Plains' survey grid (<see cref="GeneratedSettlements"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedSettlementsTests
{
    private const float Q = GeneratedWorld.MeshMetres;

    /// <summary>No model overlaps another, a pad or a track, and every one stands on a gravelled yard. The derelict share and
    /// the counts hold, and towns stand on section crossings, part of each lot left prairie. Every lane joins its section track in a T. Nothing stands
    /// in a fly-through barn's approach. The desert lays none.</summary>
    [Fact]
    public void SettlementsKeepClearAndFollowTheGrid()
    {
        Assert.Empty(GeneratedWorld.Solve(TileSolverTests.Desert, 1)!.Settlements);
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        foreach (int seed in new[] { 1, 2, 3 })
        {
            var g = GeneratedWorld.Solve(plains, seed)!;
            var s = g.Profile.Settlements;
            var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
            var models = g.Objects.Where(o => o.Kind == SeamTiles.TileObject.ModelKind).Select(o => (o.Name, Box: Box(o))).ToList();
            Assert.NotEmpty(models);
            for (int i = 0; i < models.Count; i++)
            {
                var box = models[i].Box;
                for (int j = i + 1; j < models.Count; j++)
                    Assert.False(box.Intersects(models[j].Box), $"seed {seed}: {models[i].Name} overlaps {models[j].Name} at {box.Position}");
                Assert.False(Corners(box).Any(c => g.PadAt(c.X, c.Y)), $"seed {seed}: {models[i].Name} on a pad at {box.Position}");
                Assert.False(OnTrack(g, low, box.Grow(3.5f)), $"seed {seed}: {models[i].Name} on a track at {box.Position}");
                Assert.True(Corners(box).All(c => g.YardUnder(c.X, c.Y)), $"seed {seed}: {models[i].Name} off its yard at {box.Position}");
                var at = (box.GetCenter() - low) / Q;
                Assert.True(g.GravelAt((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y)), $"seed {seed}: {models[i].Name} off gravel at {box.Position}");
            }

            var farms = g.Settlements.Where(l => l.Kind is GeneratedSettlements.Farm or GeneratedSettlements.Derelict or GeneratedSettlements.Base).ToList();
            int derelict = farms.Count(l => l.Kind != GeneratedSettlements.Farm), bases = farms.Count(l => l.Kind == GeneratedSettlements.Base);
            Assert.Equal((int)MathF.Round((float)s.DerelictShare * farms.Count), derelict);
            Assert.InRange(bases, Math.Min(s.BasesMin, derelict), s.BasesMax);
            Assert.InRange(g.Settlements.Count(l => l.Kind == GeneratedSettlements.Town), 1, s.TownsMax);
            Assert.InRange(g.Settlements.Count(l => l.Kind == GeneratedSettlements.Barn), 1, s.BarnsMax);
            Assert.True(farms.Count >= 30, $"seed {seed}: {farms.Count} farms");

            foreach (var town in g.Settlements.Where(l => l.Kind == GeneratedSettlements.Town))
            {
                var e = (town.Centre - low) / Q;
                Assert.Contains(((int)MathF.Round(e.X), 2), g.SurveyX);
                Assert.Contains(((int)MathF.Round(e.Y), 2), g.SurveyZ);
                int gravel = Enumerable.Range(-2, 4).Sum(a => Enumerable.Range(-2, 4).Count(b => g.GravelAt((int)MathF.Round(e.X) + a, (int)MathF.Round(e.Y) + b)));
                Assert.InRange(gravel, 1, 12);
            }
            foreach (var farm in farms)
            {
                var (qx, qz, dx, dz) = farm.Lane;
                Assert.True(g.TrackAt(qx, qz, dx, dz) && g.TrackAt(qx, qz, (int)farm.Front.X, (int)farm.Front.Y), $"seed {seed}: the lane at {qx},{qz} meets no track");
            }
            foreach (var barn in g.Settlements.Where(l => l.Kind == GeneratedSettlements.Barn))
            {
                var inside = models.Where(m => m.Box.Intersects(barn.Area)).Select(m => m.Name).ToList();
                Assert.Equal(new[] { "big_barn" }, inside);
            }
        }
    }

    /// <summary>A gravel yard's outline wanders in and out of its quads, yet stops square at fields and tracks. The cover
    /// keeps off wherever the gravel or its overlay shows beside a yard, and grows past the overlay's reach.</summary>
    [Fact]
    public void GravelOutlineWandersAndTheCoverFollowsIt()
    {
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        var g = GeneratedWorld.Solve(plains, 1)!;
        int n = (int)MathF.Round(2f * g.HalfExtent / Q);
        float x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        var outlined = Enumerable.Range(0, n * n).Select(k => (X: k % n, Z: k / n)).Where(q => g.Outline(q.X, q.Z) != null).ToList();
        Assert.NotEmpty(outlined);
        var cells = outlined.SelectMany(q => Enumerable.Range(0, 32 * 32).Select(k => (q.X, q.Z, P: new Vector2(x0 + (q.X * Q) + ((k % 32) + 0.5f) * 2f, z0 + (q.Z * Q) + ((k / 32) + 0.5f) * 2f)))).ToList();
        Assert.Contains(cells, c => !g.YardAt(c.X, c.Z) && g.YardField(c.P.X, c.P.Y) > 0f);
        Assert.Contains(cells, c => g.GravelAt(c.X, c.Z) && g.YardField(c.P.X, c.P.Y) < 0f);
        Assert.DoesNotContain(outlined, q => g.FieldAt(q.X, q.Z) != GeneratedWorld.Field.None);
        // A gravel quad's side on a field or a track is gravel right to the edge, away from the corners, which round.
        foreach (var (qx, qz) in Enumerable.Range(0, n * n).Select(k => (k % n, k / n)).Where(q => g.GravelAt(q.Item1, q.Item2)))
        {
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                if (g.FieldAt(qx + dx, qz + dz) == GeneratedWorld.Field.None && !g.TrackAt(qx, qz, dx, dz))
                    continue;
                for (float s = Q / 2f; s <= Q / 2f; s += 8f)
                {
                    float x = x0 + (qx * Q) + (dx != 0 ? (dx > 0 ? Q - 1f : 1f) : s), z = z0 + (qz * Q) + (dz != 0 ? (dz > 0 ? Q - 1f : 1f) : s);
                    Assert.True(g.YardField(x, z) > 0f, $"the gravel at quad {qx},{qz} stops short of its side {dx},{dz}");
                }
            }
        }
        var bare = g.Bare(0.5f, 0f);
        bool Covered(Vector2 p)
        {
            for (int k = 0; k + 2 < bare.Length; k += 3)
            {
                Vector2 a = new(bare[k].X, bare[k].Z), b = new(bare[k + 1].X, bare[k + 1].Z), c = new(bare[k + 2].X, bare[k + 2].Z);
                float d1 = (b - a).Cross(p - a), d2 = (c - b).Cross(p - b), d3 = (a - c).Cross(p - c);
                if ((d1 >= 0 && d2 >= 0 && d3 >= 0) || (d1 <= 0 && d2 <= 0 && d3 <= 0))
                    return true;
            }
            return false;
        }
        // Off the tracks' own strips, which the cover keeps off anyway.
        bool NearTrack(int qx, int qz, Vector2 p) => (g.TrackAt(qx, qz, -1, 0) && p.X - x0 - (qx * Q) < 5f) || (g.TrackAt(qx, qz, 1, 0) && x0 + ((qx + 1) * Q) - p.X < 5f)
            || (g.TrackAt(qx, qz, 0, -1) && p.Y - z0 - (qz * Q) < 5f) || (g.TrackAt(qx, qz, 0, 1) && z0 + ((qz + 1) * Q) - p.Y < 5f);
        var beside = cells.Where(c => !g.YardAt(c.X, c.Z) && !NearTrack(c.X, c.Z, c.P)).Take(4000).ToList();
        Assert.All(beside.Where(c => g.YardField(c.P.X, c.P.Y) >= 0f), c => Assert.True(Covered(c.P), $"cover on the gravel at {c.P}"));
        Assert.All(beside.Where(c => g.YardField(c.P.X, c.P.Y) <= -GeneratedWorld.YardEdgeMetres), c => Assert.False(Covered(c.P), $"no cover past the overlay at {c.P}"));
    }

    /// <summary>On a drought world the scour runs from the fields into a lot's prairie up to its noisy clearing. It carries
    /// on across a fielded side and never reaches the gravel or its overlay.</summary>
    [Fact]
    public void DroughtScourRunsIntoALotToItsClearing()
    {
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        int scoured = 0, cleared = 0, sides = 0;
        foreach (int seed in Enumerable.Range(1, 8))
        {
            var g = GeneratedWorld.Solve(plains, seed)!;
            if (!g.Drought)
                continue;
            int n = (int)MathF.Round(2f * g.HalfExtent / Q);
            float x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
            foreach (var (qx, qz) in Enumerable.Range(0, n * n).Select(k => (k % n, k / n)).Where(q => g.Clearing(q.Item1, q.Item2) != null))
            {
                for (int k = 0; k < 32 * 32; k++)
                {
                    float x = x0 + (qx * Q) + ((k % 32) + 0.5f) * 2f, z = z0 + (qz * Q) + ((k / 32) + 0.5f) * 2f;
                    bool scour = g.ScouredAt(x, z);
                    scoured += scour ? 1 : 0;
                    cleared += !scour && g.QuadScour(x, z, qx, qz) >= 0f && g.YardField(x, z) <= -GeneratedWorld.YardEdgeMetres ? 1 : 0;
                    Assert.False(scour && g.YardField(x, z) > -GeneratedWorld.YardEdgeMetres, $"seed {seed}: scour on the gravel at {x},{z}");
                }
                // Across a fielded side with no track and no gravel near, the scour carries straight on.
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    if (g.FieldAt(qx + dx, qz + dz) == GeneratedWorld.Field.None || g.YardAt(qx + dx, qz + dz) || g.TrackAt(qx, qz, dx, dz))
                        continue;
                    for (float s = 4f; s < Q; s += 8f)
                    {
                        float x = x0 + (qx * Q) + (dx != 0 ? (dx > 0 ? Q - 0.5f : 0.5f) : s), z = z0 + (qz * Q) + (dz != 0 ? (dz > 0 ? Q - 0.5f : 0.5f) : s);
                        if (g.YardField(x, z) > -GeneratedWorld.YardEdgeMetres || MathF.Abs(g.QuadScour(x + (1f * dx), z + (1f * dz), qx + dx, qz + dz)) < 0.002f)
                            continue;
                        sides++;
                        Assert.True(g.QuadScour(x + (1f * dx), z + (1f * dz), qx + dx, qz + dz) >= 0f == g.ScouredAt(x, z), $"seed {seed}: the scour stops at the lot side at {x},{z}");
                    }
                }
            }
        }
        Assert.True(scoured > 0 && cleared > 0 && sides > 0, $"lot scour {scoured}, cleared {cleared}, fielded sides {sides}");
    }

    /// <summary>A concrete elevator's painted-name variant is still the elevator: its footprint, hit points and wreck.</summary>
    [Fact]
    public void ElevatorNameVariantsAreTheElevator()
    {
        Assert.Equal("elevator_concrete", GeneratedModels.BaseOf("elevator_concrete_3"));
        Assert.Equal("barn", GeneratedModels.BaseOf("barn_derelict"));
        Assert.Equal("crate_stack", GeneratedModels.BaseOf("crate_stack"));
        Assert.Contains("elevator_concrete_4", GeneratedModels.Names);
    }

    // The model's footprint on the ground, its heading a quarter turn.
    private static Rect2 Box(GeneratedWorld.PlacedObject o)
    {
        var half = GeneratedSettlements.HalfOf(o.Name);
        if (((int)MathF.Round(o.Heading / 90f) & 1) != 0)
            half = new Vector2(half.Y, half.X);
        return new Rect2(o.Position.X - half.X, o.Position.Z - half.Y, 2f * half.X, 2f * half.Y);
    }

    private static Vector2[] Corners(Rect2 r) => new[] { r.Position, r.End, new Vector2(r.Position.X, r.End.Y), new Vector2(r.End.X, r.Position.Y) };

    // Whether a tracked quad side crosses the box.
    private static bool OnTrack(GeneratedWorld.Grid g, Vector2 low, Rect2 box)
    {
        int qx0 = (int)MathF.Floor((box.Position.X - low.X) / Q) - 1, qx1 = (int)MathF.Floor((box.End.X - low.X) / Q) + 1;
        int qz0 = (int)MathF.Floor((box.Position.Y - low.Y) / Q) - 1, qz1 = (int)MathF.Floor((box.End.Y - low.Y) / Q) + 1;
        for (int qz = qz0; qz <= qz1; qz++)
        {
            for (int qx = qx0; qx <= qx1; qx++)
            {
                float x = low.X + ((qx + 1) * Q), z = low.Y + ((qz + 1) * Q);
                if (g.TrackAt(qx, qz, 1, 0) && x > box.Position.X && x < box.End.X && low.Y + (qz * Q) < box.End.Y && z > box.Position.Y)
                    return true;
                if (g.TrackAt(qx, qz, 0, 1) && z > box.Position.Y && z < box.End.Y && low.X + (qx * Q) < box.End.X && x > box.Position.X)
                    return true;
            }
        }
        return false;
    }
}
