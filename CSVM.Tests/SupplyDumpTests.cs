using System;
using System.Linq;
using CSVM.Mech3.Generated;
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

    /// <summary>Appalachia alone names its own battery, light gun and dump parts. The other biomes name none, so they
    /// build the shared parts in the same layout. The mapped layout holds the chain and keeps every mapped part's footprint clear.
    /// A battery or light gun without a gun rig, or a light gun without a battery, fails the profile's load.</summary>
    [Fact]
    public void OnlyAppalachiaNamesItsOwnSortieModels()
    {
        foreach (string biome in BiomeProfile.Known)
        {
            var sortie = BiomeProfile.Named(biome)!.Sortie;
            if (biome == "appalachia")
            {
                Assert.Equal("flak_pit", sortie.Battery);
                Assert.Equal("mg_nest", sortie.Gun);
                Assert.Equal(new[] { "dump_stack", "crate", "dump_tarp", "dump_drums" },
                    new[] { "crate_stack", "crate", "tent_wall", "tent_bell" }.Select(sortie.DumpPart));
                continue;
            }
            Assert.Null(sortie.Battery);
            Assert.Null(sortie.Gun);
            Assert.Empty(sortie.Dump);
            Assert.Equal("tent_bell", sortie.DumpPart("tent_bell"));
        }

        var own = BiomeProfile.Named("appalachia")!.Sortie;
        float Radius(string m) => GeneratedModels.FootingOf(m)!.Reach;
        for (int seed = 0; seed < 200; seed++)
        {
            Assert.Equal(SupplyDump.Layout(seed), SupplyDump.Layout(seed, p => p));
            var parts = SupplyDump.Layout(seed, own.DumpPart);
            Assert.Equal(parts, SupplyDump.Layout(seed, own.DumpPart));
            var stacks = parts.Where(p => p.Model == "crate_stack").ToList();
            Assert.InRange(stacks.Count, 2, 3);
            for (int i = 0; i < parts.Count; i++)
            {
                Assert.All(stacks, s => Assert.True(Near(parts[i], s) <= 9.001f, $"seed {seed}: {parts[i].Model} off a stack's blast"));
                for (int j = 0; j < i; j++)
                    Assert.True(Near(parts[i], parts[j]) >= Radius(own.DumpPart(parts[i].Model)) + Radius(own.DumpPart(parts[j].Model)), $"seed {seed}: parts {j} and {i} overlap");
            }
        }

        string json = System.IO.File.ReadAllText(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "appalachia_profile.json"));
        Assert.Equal("flak_pit", BiomeProfile.Parse(json).Sortie.Battery);
        Assert.Throws<System.Text.Json.JsonException>(() => BiomeProfile.Parse(json.Replace("\"battery\": \"flak_pit\"", "\"battery\": \"crate_stack\"", StringComparison.Ordinal)));
        Assert.Throws<System.Text.Json.JsonException>(() => BiomeProfile.Parse(json.Replace("\"battery\": \"flak_pit\"", "\"battery\": null", StringComparison.Ordinal)));
        Assert.Throws<System.Text.Json.JsonException>(() => BiomeProfile.Parse(json.Replace("\"gun\": \"mg_nest\"", "\"gun\": \"crate\"", StringComparison.Ordinal)));
    }

    /// <summary>A sortie's flak places mix the biome's battery and light gun. Guns are the common defence and batteries take
    /// over as the threat rises, the first place first. Each row is a threat of one to five skulls, B a battery and G a gun.</summary>
    [Fact]
    public void FlakPlacesMixBatteriesAndGunsByThreat()
    {
        var pinned = new[]
        {
            (Slots: 1, Rows: new[] { "G", "G", "G", "G", "B" }),
            (Slots: 2, Rows: new[] { "GG", "GG", "BG", "BG", "BG" }),
            (Slots: 3, Rows: new[] { "GGG", "GGG", "BGG", "BGB", "BGB" }),
            (Slots: 4, Rows: new[] { "GGGG", "BGGG", "BGGG", "BGBG", "BGBB" }),
        };
        foreach (var (slots, rows) in pinned)
        {
            for (int threat = 1; threat <= 5; threat++)
                Assert.Equal(rows[threat - 1], string.Concat(Enumerable.Range(0, slots).Select(k => Site.Heavy(k, slots, threat) ? "B" : "G")));
        }
    }

    /// <summary>Dumps asked for round a Plains town's lot end on one ground each, clear of tracks, or stay where asked.
    /// A dump already on one ground does not move, and the same request settles the same way twice.</summary>
    [Fact]
    public void DumpsSettleOnOneGround()
    {
        var plains = SeamTiles.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        int moved = 0, total = 0, followed = 0;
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
                if (settled[0].Position != asked[0].Position)
                {
                    // A flak gun 200 m off a moved dump keeps its place about it, as Site.PlaceTargets runs Follow on this world too.
                    var gun = new PlacedTarget(MissionGenerator.FlakPrefab, asked[0].Position + new Vector3(0f, 0f, 200f), 0f, 1);
                    var drawn = asked.Append(gun).ToList();
                    var shifted = SupplyDump.Follow(drawn, SupplyDump.Settle(drawn, g, probe, CareerTunes.Default), probe, CareerTunes.Default)[^1].Position;
                    var to = gun.Position + settled[0].Position - asked[0].Position;
                    Assert.True(shifted == gun.Position || new Vector2(shifted.X - to.X, shifted.Z - to.Z).Length() <= 72f, $"seed {seed}: the gun at {gun.Position} left {to} for {shifted}");
                    followed += shifted != gun.Position ? 1 : 0;
                }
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
        Assert.True(followed > 0, "no flak gun followed its moved dump");
    }

    private static float Near((string Model, float X, float Z, float Heading) a, (string Model, float X, float Z, float Heading) b) =>
        MathF.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z)));

    private sealed class Probe : IGroundProbe
    {
        private readonly GeneratedWorld.Grid _g;

        public Probe(GeneratedWorld.Grid g) => _g = g;

        public GroundSample? Sample(float x, float z) => new GroundSample(_g.HeightAt(x, z), _g.WaterAt(x, z));

        public bool Occupied(float x, float z, float radius) => _g.Objects.Any(o => new Vector2(o.Position.X - x, o.Position.Z - z).Length() < radius + o.Radius);
    }
}
