using System;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The towns' street lamps (<see cref="GeneratedSettlements.Lamps"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class StreetLampsTests
{
    private static readonly SeamTiles Plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));

    private readonly ITestOutputHelper _out;

    public StreetLampsTests(ITestOutputHelper output) => _out = output;

    /// <summary>A Plains world's main streets and seed 1's coal towns stand lamps, the Plains' the same on a second solve.
    /// Each stands clear of every model, track and the rail, and placing them moves no other object.</summary>
    [Fact]
    public void LampsAreStableAndClear()
    {
        Check(GeneratedWorld.Solve(Plains, 1)!, () => GeneratedWorld.Solve(Plains, 1)!, "street_lamp");
        // A second Appalachia solve costs seconds; its determinism is AppalachiaSweepTests'.
        Check(ParallelRidgesTests.SeedOne.Value, () => ParallelRidgesTests.SeedOne.Value, "pole_lamp");
    }

    /// <summary>The ground is cut to a grid about every lamp, with a corner under each. The faithful point light is read
    /// at vertices alone, so without one a lamp lights no pool in Original graphics.</summary>
    [Fact]
    public void TheGroundHasACornerUnderEveryLamp()
    {
        var gz = GeneratedWorldTests.HandBuiltWorld(out _, out _, out _);
        GeneratedWorld.Apply(gz, 1, Plains);
        var corners = gz.Meshes.SelectMany(m => m.Vertices).ToList();
        var lamps = GeneratedSettlements.Lamps(gz.Generated!);
        Assert.NotEmpty(lamps);
        Assert.All(lamps, l => Assert.Contains(corners, v => MathF.Abs(v.X - l.Position.X) < 0.01f && MathF.Abs(v.Z - l.Position.Z) < 0.01f));
    }

    private void Check(GeneratedWorld.Grid g, Func<GeneratedWorld.Grid> again, string model)
    {
        var objects = g.Objects.ToList();
        var lamps = GeneratedSettlements.Lamps(g);
        _out.WriteLine($"{g.Profile.Biome} seed {g.Seed}: {lamps.Count} lamp(s) in {g.Settlements.Count(s => s.Kind == GeneratedSettlements.Town)} town(s) and {g.CoalTowns.Count} coal town(s)");
        Assert.Contains(lamps, l => l.Name == model);
        Assert.Equal(objects, g.Objects);
        Assert.Equal(lamps, GeneratedSettlements.Lamps(again()));
        foreach (var l in lamps)
        {
            var p = new Vector2(l.Position.X, l.Position.Z);
            Assert.DoesNotContain(g.Objects, o => new Vector2(o.Position.X, o.Position.Z).DistanceTo(p) < o.Radius + 1f);
            Assert.False(GeneratedSettlements.TrackNear(g, p, 4f), $"a lamp on a track at {p}");
            Assert.Null(g.Lines?.Rail?.Nearest(p.X, p.Y, 8f));
            Assert.False(g.WaterAt(p.X, p.Y));
            Assert.DoesNotContain(g.CoalTowns, t => t.Footprints.Any(f => f.HasPoint(new Vector2((p - t.Origin).Dot(t.Along), (p - t.Origin).Dot(t.Up)))));
        }
    }
}
