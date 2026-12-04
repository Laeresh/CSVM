using System;
using System.Linq;
using CSVM.Mech3;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>A supply dump's drawn layout (<see cref="SupplyDump.Layout"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class SupplyDumpTests
{
    /// <summary>A seed always draws the same layout, and layouts vary. The counted stack stands at the middle with another
    /// stack. Every part lies within 9 m of each stack, its full blast, and inside the dump's 19 m footprint.</summary>
    [Fact]
    public void LayoutsVaryAndHoldTheChain()
    {
        var shapes = new System.Collections.Generic.HashSet<string>();
        for (int seed = 0; seed < 200; seed++)
        {
            var parts = SupplyDump.Layout(seed);
            Assert.Equal(parts, SupplyDump.Layout(seed));
            Assert.Equal(("crate_stack", 0f, 0f), (parts[0].Model, parts[0].X, parts[0].Z));
            var stacks = parts.Where(p => p.Model == "crate_stack").ToList();
            Assert.InRange(stacks.Count, 2, 3);
            foreach (var p in parts)
            {
                Assert.All(stacks, s => Assert.True(MathF.Sqrt(((p.X - s.X) * (p.X - s.X)) + ((p.Z - s.Z) * (p.Z - s.Z))) <= 9.001f, $"seed {seed}: {p.Model} off a stack's blast"));
                Assert.True(MathF.Sqrt((p.X * p.X) + (p.Z * p.Z)) + 2.6f < 19f);
            }
            shapes.Add(string.Join(",", parts.Select(p => p.Model)));
        }
        Assert.True(shapes.Count > 10, $"{shapes.Count} part lists");
    }

    /// <summary>Dumps asked for round a Plains town's lot end on one ground each, clear of tracks, or stay where asked.
    /// A dump already on one ground does not move, and the same request settles the same way twice.</summary>
    [Fact]
    public void DumpsSettleOnOneGround()
    {
        var plains = SeamTiles.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        int moved = 0, total = 0;
        foreach (int seed in new[] { 1, 2 })
        {
            var g = GeneratedWorld.Solve(plains, seed)!;
            var probe = new Probe(g);
            foreach (var town in g.Settlements.Where(s => s.Kind == GeneratedSettlements.Town))
            {
                var asked = Enumerable.Range(0, 4).Select(i => new PlacedTarget("supply_dump",
                    new Vector3(town.Centre.X + (90f * MathF.Sin(i * MathF.PI / 2f)), 0f, town.Centre.Y + (90f * MathF.Cos(i * MathF.PI / 2f))), 0f, 1)).ToList();
                var settled = SupplyDump.Settle(asked, g, probe, CareerTunes.Default);
                Assert.Equal(settled, SupplyDump.Settle(asked, g, probe, CareerTunes.Default));
                for (int i = 0; i < asked.Count; i++)
                {
                    var a = new Vector2(asked[i].Position.X, asked[i].Position.Z);
                    var s = new Vector2(settled[i].Position.X, settled[i].Position.Z);
                    total++;
                    if (SupplyDump.OneGround(g, a))
                        Assert.Equal(a, s);
                    else if (a != s)
                    {
                        moved++;
                        Assert.True(SupplyDump.OneGround(g, s), $"seed {seed}: the dump at {a} settled across two grounds at {s}");
                    }
                }
            }
        }
        Assert.True(moved > 0, $"none of {total} dumps moved");
    }

    private sealed class Probe : IGroundProbe
    {
        private readonly GeneratedWorld.Grid _g;

        public Probe(GeneratedWorld.Grid g) => _g = g;

        public GroundSample? Sample(float x, float z) => new GroundSample(_g.HeightAt(x, z), _g.WaterAt(x, z));

        public bool Occupied(float x, float z, float radius) => _g.Objects.Any(o => new Vector2(o.Position.X - x, o.Position.Z - z).Length() < radius + o.Radius);
    }
}
