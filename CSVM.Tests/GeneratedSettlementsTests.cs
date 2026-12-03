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

    /// <summary>The cover keeps off a gravel yard's spill onto the ground beside where its overlay shows, and grows past it.
    /// The spill field falls a metre a metre from a yard's side.</summary>
    [Fact]
    public void CoverKeepsOffTheGravelSpill()
    {
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        var g = GeneratedWorld.Solve(plains, 1)!;
        int n = (int)MathF.Round(2f * g.HalfExtent / Q);
        var (qx, qz) = Enumerable.Range(0, n * n).Select(k => (k % n, k / n))
            .First(q => g.GravelAt(q.Item1, q.Item2) && !Enumerable.Range(-1, 3).Any(d => g.YardAt(q.Item1 + 1, q.Item2 + d) || g.YardAt(q.Item1 + 2, q.Item2 + d)));
        float side = g.Centre.X - g.HalfExtent + ((qx + 1) * Q), mid = g.Centre.Y - g.HalfExtent + ((qz + 0.5f) * Q) + 1f;
        Assert.Equal(0f, g.YardEdgeAt(side, mid), 3);
        Assert.Equal(-4f, g.YardEdgeAt(side + 4f, mid), 3);
        bool Covered(float x, float z)
        {
            var t = g.Bare(0.5f, 0f);
            for (int k = 0; k + 2 < t.Length; k += 3)
            {
                Vector2 a = new(t[k].X, t[k].Z), b = new(t[k + 1].X, t[k + 1].Z), c = new(t[k + 2].X, t[k + 2].Z), p = new(x, z);
                float d1 = (b - a).Cross(p - a), d2 = (c - b).Cross(p - b), d3 = (a - c).Cross(p - c);
                if ((d1 >= 0 && d2 >= 0 && d3 >= 0) || (d1 <= 0 && d2 <= 0 && d3 <= 0))
                    return true;
            }
            return false;
        }
        Assert.False(Covered(side + 4f, mid));
        // Opaque within 8 m of the yard, clear beyond, as a two-row strip reads.
        g.YardEdge = (new[] { 0f, 0f, 1f, 1f }, 2, 2);
        Assert.True(Covered(side + 4f, mid));
        Assert.False(Covered(side + 12f, mid));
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
