using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.City;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// Where the city's block dressing stands (<see cref="CityDressing"/>). Each shipped floor variant's slots lie on its free
/// ground. A block stands the slots of the variant <see cref="CityGround.Pick"/> gives its cell.
/// </summary>
[Trait("Tier", "Quick")]
public sealed class CityDressingTests
{
    private static readonly string Folder = Path.Combine(TestData.RepoRoot, "CSVM", "data", "city_models", "C5");

    private static string GroundJson => File.ReadAllText(Path.Combine(Folder, "ground_layout.json"));

    private static CityGround.PaintLayout Cblock7 => CityGround.Layout.Parse(GroundJson).Paints["cblock7"];

    private static CityGround.Layout C2Layout =>
        CityGround.Layout.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "city_models", "C2", "ground_layout.json")));

    /// <summary>Every slot of every shipped variant stands in a layout cell, off the streets and outside every lot drawn
    /// again a tile over. A tree stands a crown clear of the lots, and a run stretches by at most a quarter.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void ShippedSlotsStandOnFreeGround()
    {
        var files = Directory.GetFiles(Path.Combine(Folder, "ground"), "cblock*-*.json");
        // The diagonal strips, and cblock4's set standing across cblock2's street (Decision 28).
        foreach (string combination in new[] { "cblock2-", "cblock2-cblock4-" })
            Assert.Contains(files, f => Path.GetFileName(f).StartsWith(combination, StringComparison.Ordinal));
        foreach (string file in files)
        {
            string[] combination = Path.GetFileNameWithoutExtension(file).Split('-');
            var spec = CityGround.Layout.Parse(GroundJson).Paints[combination[0]];
            var layout = CityDressing.ParseVariant(File.ReadAllText(file));
            var lots = CityDressing.Lots(GroundJson, combination[1]);
            var slots = CityDressing.Slots(layout, lots, spec);
            var kinds = slots.Select(s => s.Kind).ToHashSet();
            Assert.True(new[] { "gd_fence", "gd_hedge", "gd_sedan", "gd_ashcans", CityDressing.Tree }.All(kinds.Contains),
                $"{file}: kinds {string.Join(", ", kinds)}");
            foreach (var slot in slots)
            {
                Assert.True(InCell(layout, slot.At), $"{file}: {slot.Kind} at {slot.At} in no cell");
                Assert.False(OnStreet(spec, slot.At), $"{file}: {slot.Kind} at {slot.At} on a street");
                Assert.False(UnderLot(lots, slot.At), $"{file}: {slot.Kind} at {slot.At} under a lot");
                Assert.InRange(slot.Stretch, 0.5f, 1.25f);
                Assert.InRange(slot.Keep, 0.01f, 1f);
                if (slot.Kind == CityDressing.Tree)
                {
                    for (int a = 0; a < 16; a++)
                    {
                        var round = slot.At + (new Vector2(MathF.Cos(a * MathF.Tau / 16f), MathF.Sin(a * MathF.Tau / 16f)) * (5.4f / 256f));
                        Assert.False(UnderLot(lots, round), $"{file}: tree at {slot.At} within a crown of a lot");
                    }
                }
            }
        }
    }

    /// <summary>Open ground stands no building, so its dressing holds nothing that reads as one: no wall and no shed. Its
    /// parks stand trees and benches, and its parking lots cars.</summary>
    [Fact]
    public void OpenGroundStandsNothingBuildingLike()
    {
        var files = Directory.GetFiles(Path.Combine(Folder, "ground"), "cblock*-none-*.json");
        Assert.Equal(12, files.Length);
        var paints = CityGround.Layout.Parse(GroundJson).Paints;
        foreach (string file in files)
        {
            var layout = CityDressing.ParseVariant(File.ReadAllText(file));
            var kinds = CityDressing.Slots(layout, CityDressing.Lots(GroundJson, "none"), paints[Path.GetFileName(file).Split('-')[0]])
                .Select(s => s.Kind).ToHashSet();
            Assert.False(kinds.Contains("gd_wall") || kinds.Contains("gd_shed"), $"{file}: kinds {string.Join(", ", kinds)}");
            Assert.True(new[] { CityDressing.Tree, "gd_bench", "gd_sedan" }.All(kinds.Contains), $"{file}: kinds {string.Join(", ", kinds)}");
        }
    }

    /// <summary>On a polygon over many blocks, at an offset UV, each instance carries the variant the shader's pick gives
    /// the cell under it. Every block stands only its own variant's slot.</summary>
    [Fact]
    public void EachBlockStandsTheVariantTheFloorDraws()
    {
        var spec = Cblock7;
        // Four variants, each one slot at the layout frame's middle, kept on every block.
        var variants = Enumerable.Range(0, 4)
            .Select(n => new List<CityDressing.Slot> { new($"v{n}", new Vector2(1f, 1f), 0f, 1f, 0, 1f) })
            .ToList<List<CityDressing.Slot>?>();
        foreach (var offset in new[] { Vector2.Zero, new Vector2(3f, -7f), new Vector2(0.004f, -0.006f) })
        {
            var placed = new List<CityDressing.Placed>();
            CityDressing.Stand(Square(-2560f, -1280f, 2048f, 5f), offset, spec, variants, null, placed);
            Assert.True(placed.Count >= 49, $"offset {offset}: {placed.Count} placed");
            foreach (var p in placed)
            {
                var cell = CityGround.CellOf(spec, p.Transform.Origin.X, p.Transform.Origin.Z);
                Assert.Equal(cell, p.Cell);
                Assert.Equal((int)(CityGround.Pick(cell.I, cell.J) % 4u), p.Variant);
                Assert.Equal($"v{p.Variant}", p.Kind);
                Assert.Equal(5f, p.Transform.Origin.Y, 3);
            }
            Assert.Equal(placed.Count, placed.Select(p => p.Cell).Distinct().Count());
            Assert.True(placed.Select(p => p.Variant).Distinct().Count() == 4, "every variant stands somewhere");
        }
    }

    /// <summary>On a diagonal paint every layout frame straddles strips. A slot stands wherever the strip under it draws
    /// its variant. So a frame keeps the slots of every strip it holds, not only of the strip at its middle.</summary>
    [Fact]
    public void AFrameAcrossStripsKeepsEveryStripsSlots()
    {
        var spec = CityGround.Layout.Parse(GroundJson).Paints["cblock2"];
        // Three variants, each the same 8 x 8 grid of slots over the frame, kept on every block.
        var grid = Enumerable.Range(0, 64).Select(i => new Vector2(0.5f + (((i % 8) + 0.5f) / 8f), 0.5f + (((i / 8) + 0.5f) / 8f))).ToList();
        var variants = Enumerable.Range(0, 3)
            .Select(n => grid.Select(at => new CityDressing.Slot($"v{n}", at, 0f, 1f, 0, 1f)).ToList())
            .ToList<List<CityDressing.Slot>?>();
        var placed = new List<CityDressing.Placed>();
        CityDressing.Stand(Square(0f, 0f, 1024f, 0f), Vector2.Zero, spec, variants, null, placed);
        int expected = 0;
        for (int ku = -1; ku <= 4; ku++)
        {
            for (int kv = -1; kv <= 4; kv++)
                expected += grid.Count(g => (g.X + ku) * 256f is >= 0f and <= 1024f && (g.Y + kv) * 256f is >= 0f and <= 1024f);
        }
        Assert.Equal(expected, placed.Count);
        foreach (var p in placed)
        {
            var cell = CityGround.CellOf(spec, p.Transform.Origin.X, p.Transform.Origin.Z);
            Assert.Equal(cell, p.Cell);
            Assert.Equal($"v{CityGround.Pick(cell.I, cell.J) % 3u}", p.Kind);
        }
        Assert.True(placed.Select(p => p.Variant).Distinct().Count() == 3, "every variant stands somewhere");
    }

    /// <summary>On a polygon laid mirrored, or turned a quarter or a half, a slot stands at its place in the polygon's UV,
    /// once a repeat. A slot whose yaw runs along the layout's U faces along the frame's U.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void AFramedPolygonStandsItsSlotsInItsOwnUv(int frame)
    {
        var variants = new List<List<CityDressing.Slot>?> { new() { new("one", new Vector2(1.25f, 0.75f), 0f, 1f, 0, 1f) } };
        var offset = new Vector2(3f, -2f);
        var placed = new List<CityDressing.Placed>();
        CityDressing.Stand(Square(0f, 0f, 1024f, 0f), offset, Cblock7, variants, null, placed, frame);
        Assert.Equal(16, placed.Count);
        var (fu, fv) = CityGround.Frames[frame];
        foreach (var p in placed)
        {
            var xz = new Vector2(p.Transform.Origin.X, p.Transform.Origin.Z);
            var uv = (new Vector2(fu.Dot(xz), fv.Dot(xz)) / 256f) + offset;
            Assert.Equal(0.25f, uv.X - MathF.Floor(uv.X), 3);
            Assert.Equal(0.75f, uv.Y - MathF.Floor(uv.Y), 3);
            Assert.Equal(fu.X, p.Transform.Basis.X.X, 3);
            Assert.Equal(fu.Y, p.Transform.Basis.X.Z, 3);
        }
    }

    /// <summary>A slot kept on half the blocks stands on about half of them, the same ones on every run. It stands on
    /// none where the cover refuses its foot.</summary>
    [Fact]
    public void ABlockRollsItsSlotsAndTheCoverRefuses()
    {
        var spec = Cblock7;
        var variants = new List<List<CityDressing.Slot>?> { new() { new("half", new Vector2(1f, 1f), 0f, 1f, 7, 0.5f) } };
        var square = Square(0f, 0f, 2560f, 0f);
        var first = new List<CityDressing.Placed>();
        var again = new List<CityDressing.Placed>();
        CityDressing.Stand(square, Vector2.Zero, spec, variants, null, first);
        CityDressing.Stand(square, Vector2.Zero, spec, variants, null, again);
        Assert.InRange(first.Count, 30, 70);
        Assert.Equal(first.Select(p => p.Cell), again.Select(p => p.Cell));
        var none = new List<CityDressing.Placed>();
        CityDressing.Stand(square, Vector2.Zero, spec, variants, _ => true, none);
        Assert.Empty(none);
    }

    /// <summary>A suburb layout names its trees: each tree cell stands one tree at its middle, its species and size from
    /// the crown's box. No rule of a city block's lawns adds another. A pad stands a garage with its doors toward
    /// its driveway, the driveway a car past its middle, and a hedge line its pieces.</summary>
    [Fact]
    public void ASuburbLayoutStandsItsTreeCellsAndItsParcelsPieces()
    {
        const string json = """
            {"cells": [
              {"kind": "lawn", "region": "lawn", "rect": [0.1, 0.1, 0.5, 0.5]},
              {"kind": "concrete", "region": "drive", "rect": [0.11, 0.03906, 0.13188, 0.25]},
              {"kind": "concrete", "region": "pad", "rect": [0.11, 0.25, 0.15219, 0.29297]},
              {"kind": "tree", "region": "tree", "rect": [0.3, 0.3, 0.3625, 0.3625]},
              {"kind": "tree", "region": "tree", "rect": [0.4, 0.4, 0.42734, 0.42734]}],
             "lines": [{"kind": "hedge", "line": [0.2, 0.45, 0.4, 0.45]}]}
            """;
        var layout = CityDressing.ParseVariant(json);
        Assert.True(layout.Parcels);
        var slots = CityDressing.Slots(layout, new List<Vector2[]>(), C2Layout.Paints["resblock1"]);
        Assert.Equal(7, slots.Count(s => s.Kind == "gd_hedge"));
        Assert.DoesNotContain(slots, s => s.Kind is "gd_bench" or CityDressing.Tree);
        var broad = Assert.Single(slots, s => s.Kind == "yardtree_broad");
        Assert.Equal(new Vector2(1.33125f, 1.33125f), broad.At);
        Assert.Equal(8f / 7.4f, broad.Size, 3);
        Assert.Equal(1f, broad.Keep);
        Assert.Equal(broad.Size, broad.Turn.Y.Y, 5);
        Assert.Equal(3.5f / 3f, Assert.Single(slots, s => s.Kind == "yardtree_citrus").Size, 2);
        var garage = Assert.Single(slots, s => s.Kind == "gd_garage");
        Assert.Equal(MathF.PI / 2f, garage.Yaw, 4);
        Assert.InRange(garage.At.Y, 1.25f, 1.29297f);
        var car = Assert.Single(slots, s => s.Kind is "gd_sedan" or "gd_truck");
        Assert.InRange(car.At.Y, 1.15f, 1.25f);
        Assert.InRange(car.At.X, 1.11f, 1.13188f);
        // A piece keeps a metre and its reach off a spot where the original stands a card.
        var kept = CityDressing.Slots(layout, new List<Vector2[]>(), C2Layout.Paints["resblock1"], new[] { new Vector2(0.125f, 0.27f) });
        Assert.DoesNotContain(kept, s => s.Kind == "gd_garage");
    }

    /// <summary>Every shipped suburb variant parses into slots on its free ground, in the frame a block shifts. It stands
    /// one tree per tree cell and nothing else of a tree. A garage stands only on a pad and a car only on a driveway,
    /// each off the spots of the original's palm cards. A city block's layout is no suburb layout.</summary>
    [Fact]
    public void ShippedSuburbLayoutsStandTheirYards()
    {
        string folder = Path.Combine(TestData.RepoRoot, "CSVM", "data", "city_models", "C2");
        string ground = File.ReadAllText(Path.Combine(folder, "ground_layout.json"));
        var files = Directory.GetFiles(Path.Combine(folder, "ground"), "resblock*-*.json");
        Assert.Equal(20, files.Length);
        var kinds = new HashSet<string>();
        foreach (string file in files)
        {
            string set = Path.GetFileNameWithoutExtension(file).Split('-')[1];
            var spec = C2Layout.Paints[set];
            var layout = CityDressing.ParseVariant(File.ReadAllText(file));
            Assert.True(layout.Parcels, file);
            var lots = CityDressing.Lots(ground, set);
            var spots = CityDressing.Spots(ground, set);
            Assert.InRange(spots.Count, 4, 9);
            var slots = CityDressing.Slots(layout, lots, spec, spots);
            Assert.Equal(layout.Cells.Count(c => c.Region == "tree"), slots.Count(s => s.Kind.StartsWith("yardtree_", StringComparison.Ordinal)));
            Assert.DoesNotContain(slots, s => s.Kind == CityDressing.Tree);
            foreach (var slot in slots)
            {
                Assert.True(slot.At.X is >= 0.5f and < 1.5f && slot.At.Y is >= 0.5f and < 1.5f, $"{file}: {slot.Kind} at {slot.At} off the shifted frame");
                var at = new Vector2(slot.At.X - MathF.Floor(slot.At.X), slot.At.Y - MathF.Floor(slot.At.Y));
                string? region = layout.Cells.LastOrDefault(c => c.Rect.Grow(1e-4f).HasPoint(at))?.Region;
                Assert.True(region != null, $"{file}: {slot.Kind} at {at} in no cell");
                Assert.False(OnStreet(spec, at), $"{file}: {slot.Kind} at {at} on a street");
                Assert.False(UnderLot(lots, at), $"{file}: {slot.Kind} at {at} under a lot");
                Assert.InRange(slot.Stretch, 0.5f, 1.25f);
                Assert.InRange(slot.Keep, 0.01f, 1f);
                if (slot.Kind.StartsWith("yardtree_", StringComparison.Ordinal))
                {
                    Assert.Equal("tree", region);
                    Assert.InRange(slot.Size, 0.6f, 1.6f);
                }
                else if (slot.Stretch == 1f && !slot.Kind.Contains("hedge", StringComparison.Ordinal))
                {
                    Assert.DoesNotContain(spots, s => s.DistanceTo(at) < 1f / 128f);
                }
                if (slot.Kind == "gd_garage")
                    Assert.Equal("pad", region);
                if (slot.Kind is "gd_sedan" or "gd_truck")
                    Assert.Contains(layout.Cells, c => c.Region == "drive" && c.Rect.HasPoint(at));
            }
            kinds.UnionWith(slots.Select(s => s.Kind));
        }
        Assert.True(new[] { "gd_fence", "gd_hedge", "gd_wall", "gd_garage", "gd_sedan", "gd_shed", "gd_laundry", "gd_ashcans", "gd_bench", "gd_tank",
            "yardtree_broad", "yardtree_oak", "yardtree_mid", "yardtree_gum", "yardtree_citrus", "yardtree_cypress" }.All(kinds.Contains),
            $"kinds {string.Join(", ", kinds)}");
        string city = Directory.GetFiles(Path.Combine(Folder, "ground"), "cblock*-*.json")[0];
        Assert.False(CityDressing.ParseVariant(File.ReadAllText(city)).Parcels);
        Assert.Empty(CityDressing.Spots(GroundJson, "cblock1"));
    }

    [Fact]
    public void ATintedBufferGivesEachRowAColourOfItsSeedBeforeItsCustomData()
    {
        var rows = new List<(Transform3D Xf, Color Custom)>
        {
            (new Transform3D(Basis.Identity, new Vector3(1f, 2f, 3f)), new Color(4f, 5f, 6f, 1234567f)),
            (new Transform3D(Basis.Identity, new Vector3(7f, 8f, 9f)), new Color(4f, 5f, 6f, 7654321f)),
        };
        float[] plain = CityDressing.Buffer(rows, Vector3.Zero);
        float[] tinted = CityDressing.Tinted(plain, 0.14f);
        Assert.Equal(40, tinted.Length);
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(plain[(i * 16)..((i * 16) + 12)], tinted[(i * 20)..((i * 20) + 12)]);
            Assert.Equal(plain[((i * 16) + 12)..((i * 16) + 16)], tinted[((i * 20) + 16)..((i * 20) + 20)]);
            Assert.All(tinted[((i * 20) + 12)..((i * 20) + 15)], c => Assert.InRange(c, 0.79f, 1f));
            Assert.Equal(1f, tinted[(i * 20) + 15]);
        }
        Assert.NotEqual(tinted[13], tinted[33]);
        Assert.Equal(tinted, CityDressing.Tinted(plain, 0.14f));
    }

    // A flat square from (x, z) of the given edge at height y, as two triangles.
    private static List<Vector3> Square(float x, float z, float edge, float y) => new()
    {
        new(x, y, z), new(x + edge, y, z), new(x + edge, y, z + edge),
        new(x, y, z), new(x + edge, y, z + edge), new(x, y, z + edge),
    };

    private static bool OnStreet(CityGround.PaintLayout spec, Vector2 p) => spec.Streets.Any(s =>
    {
        float c = s.Axis.Dot(p) - s.Centre;
        return MathF.Abs(c - MathF.Round(c)) <= s.Half;
    });

    // Whether a slot's UV point, or the same ground a whole tile over, lies in a layout cell, back in the layout's frame.
    private static bool InCell(CityDressing.VariantLayout layout, Vector2 uv)
    {
        for (int du = -3; du <= 3; du++)
        {
            for (int dv = -3; dv <= 3; dv++)
            {
                var q = uv + new Vector2(du, dv);
                var p = layout.Frame is { } f ? new Vector2((q - f.Origin).Dot(f.X), (q - f.Origin).Dot(f.Y)) : q;
                if (layout.Cells.Any(c => c.Rect.HasPoint(p)) && (layout.Frame != null || (du == 0 && dv == 0)))
                    return true;
            }
        }
        return false;
    }

    private static bool UnderLot(List<Vector2[]> lots, Vector2 p)
    {
        var q = new Vector2(p.X - MathF.Floor(p.X), p.Y - MathF.Floor(p.Y));
        foreach (var poly in lots)
        {
            for (int du = -1; du <= 1; du++)
            {
                for (int dv = -1; dv <= 1; dv++)
                {
                    var r = q - new Vector2(du, dv);
                    var signs = Enumerable.Range(0, poly.Length).Select(i =>
                    {
                        var a = poly[i];
                        var b = poly[(i + 1) % poly.Length];
                        float inside = (((b.X - a.X) * (r.Y - a.Y)) - ((b.Y - a.Y) * (r.X - a.X))) / (b - a).Length();
                        return MathF.Abs(inside) < 0.03f / 256f ? 0 : MathF.Sign(inside);
                    }).Distinct().ToList();
                    if (signs.Count == 1 && signs[0] != 0)
                        return true;
                }
            }
        }
        return false;
    }
}
