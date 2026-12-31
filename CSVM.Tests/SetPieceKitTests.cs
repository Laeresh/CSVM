using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The set-piece kit (<see cref="SetPieceKit"/>): which pieces a span of a given length and ground takes, and
/// that they meet where the generator's files meet.</summary>
[Trait("Tier", "Quick")]
public class SetPieceKitTests
{
    /// <summary>B6's longest viaduct at 20 m takes seven whole bays centred between the abutments. Its arches sink into
    /// the ground, so no pier stands, and each pier line in the river takes a starling.</summary>
    [Fact]
    public void ViaductAtTwentyMetresTakesWholeBaysAndNoPiers()
    {
        var ground = Enumerable.Range(0, 41).Select(i => Math.Abs((i * 10f) - 200f) < 65f ? 23f : 20f).ToArray();
        var pieces = SetPieceKit.Viaduct(400f, ground, 21f);
        var bays = pieces.Where(p => p.Model == "viaduct_bay").Select(p => p.Along).OrderBy(a => a).ToArray();
        var ends = pieces.Where(p => p.Model == "viaduct_abutment").ToArray();
        Assert.Equal(7, bays.Length);
        Assert.Equal(42.5f, ends[0].Along);
        Assert.Equal(357.5f, ends[1].Along);
        Assert.Equal(180f, ends[1].Heading);
        for (int j = 0; j < bays.Length; j++)
            Assert.Equal(42.5f + ((j + 0.5f) * SetPieceKit.Pitch), bays[j], 3);
        Assert.DoesNotContain(pieces, p => p.Model.StartsWith("viaduct_pier_", StringComparison.Ordinal));
        var starlings = pieces.Where(p => p.Model == "viaduct_starling").ToArray();
        Assert.Equal(new[] { 177.5f, 222.5f }, starlings.Select(p => p.Along).OrderBy(a => a));
        Assert.All(starlings, p => Assert.Equal(-27f, p.Y));
        Assert.Contains(pieces, p => p.Model == "signal_box" && float.IsNaN(p.Y));
    }

    /// <summary>At 30 m each pier is the shortest that reaches its ground and its top meets the arches' springing.</summary>
    [Fact]
    public void ViaductAtThirtyMetresStandsPiersUnderTheSpringing()
    {
        var ground = Enumerable.Range(0, 41).Select(i => Math.Abs((i * 10f) - 200f) < 65f ? 33f : 30f).ToArray();
        var piers = SetPieceKit.Viaduct(400f, ground, 29f).Where(p => p.Model.StartsWith("viaduct_pier_", StringComparison.Ordinal)).ToArray();
        Assert.Equal(6, piers.Length);
        foreach (var p in piers)
        {
            int h = int.Parse(p.Model["viaduct_pier_".Length..]);
            Assert.Equal(-SetPieceKit.Spring, p.Y + h);
            Assert.Equal(Math.Abs(p.Along - 200f) < 65f ? 12 : 8, h);
        }
    }

    /// <summary>A trestle is level over its water in whole bays. Ramps lead down from each end, each bay starting where the last
    /// one ended, until the deck is in the ground. That takes four over a bed 5.6 m down and two up on a bank.</summary>
    [Fact]
    public void ATrestleRampsDownToTheGroundAtEachEnd()
    {
        var pieces = SetPieceKit.Trestle(100f, 230f, s => s < 100f ? 2f : 5.6f).OrderBy(p => p.Along).ToArray();
        Assert.Equal(new[] { "trestle_ramp", "trestle_bay", "trestle_ramp" }, pieces.Select(p => p.Model).Where((m, k) => k == 0 || m != pieces[k - 1].Model));
        Assert.Equal((2, 8, 4), (pieces.Count(p => p.Heading == 180f), pieces.Count(p => p.Model == "trestle_bay"), pieces.Count(p => p.Model == "trestle_ramp" && p.Heading == 0f)));
        for (int k = 1; k < pieces.Length; k++)
            Assert.Equal(pieces[k - 1].Along + SetPieceKit.TrestleBay, pieces[k].Along, 3);
        Assert.All(pieces.Where(p => p.Model == "trestle_bay"), p => Assert.Equal(-SetPieceKit.TrestleDeck, p.Y));
        Assert.Equal(new[] { 0f, 1.5f, 3f, 4.5f }, pieces.TakeLast(4).Select(p => -SetPieceKit.TrestleDeck - p.Y).Select(y => MathF.Round(y, 3)));
    }

    /// <summary>Where the ground rises at the ends, a bay whose arch feet would stand buried past the limit is left to
    /// the bank. The abutments move in with it.</summary>
    [Fact]
    public void ViaductDropsBaysBuriedAtItsEnds()
    {
        var ground = Enumerable.Range(0, 41).Select(i => i is < 8 or > 32 ? 5f : 25f).ToArray();
        var pieces = SetPieceKit.Viaduct(400f, ground, 24f);
        var ends = pieces.Where(p => p.Model == "viaduct_abutment").Select(p => p.Along).ToArray();
        Assert.Equal(5, pieces.Count(p => p.Model == "viaduct_bay"));
        Assert.Equal(new[] { 87.5f, 312.5f }, ends);
    }

    /// <summary>A tunnel of 180 m: two portals facing out, a mouth piece behind each facing in from its portal. Two
    /// deep segments lie end to end between. A tunnel of two segments takes one mouth piece.</summary>
    [Fact]
    public void TunnelLaysSegmentsBetweenItsPortals()
    {
        foreach (bool small in new[] { false, true })
        {
            var pieces = SetPieceKit.Tunnel(180f, small);
            string b = small ? "_small" : string.Empty;
            var portals = pieces.Where(p => p.Model == "tunnel_portal" + b).ToArray();
            var mouths = pieces.Where(p => p.Model == "tunnel_lining_mouth" + b).ToArray();
            var lining = pieces.Where(p => p.Model == "tunnel_lining" + b).Select(p => p.Along).ToArray();
            Assert.Equal(new[] { 2f, 178f }, portals.Select(p => p.Along));
            Assert.Equal(new[] { 0f, 180f }, portals.Select(p => p.Heading));
            Assert.Equal(new[] { 18f, 162f }, mouths.Select(p => p.Along));
            Assert.Equal(new[] { 0f, 180f }, mouths.Select(p => p.Heading));
            Assert.Equal(new[] { 66f, 90f }, lining);
            Assert.Equal(162f - (2f * SetPieceKit.Segment), lining[^1] + SetPieceKit.Segment);
            Assert.Equal(new[] { "tunnel_lining_mouth" + b }, SetPieceKit.Tunnel(80f, small).Where(p => p.Model.StartsWith("tunnel_lining", StringComparison.Ordinal)).Select(p => p.Model));
        }
        Assert.Equal((20f, 8f, 14f), SetPieceKit.Bore(small: false));
    }

    /// <summary>Along the debug tunnel of either bore, a lamp stands every niche pitch from one mouth piece's start to
    /// the other's end. Their sides alternate, through the turned mouth piece too.</summary>
    [Fact]
    public void TunnelLampsKeepTheNicheRhythmThroughTheBore()
    {
        foreach (bool small in new[] { false, true })
        {
            const float length = (2f * SetPieceKit.PortalDepth) + (14f * SetPieceKit.Segment);
            var lamps = SetPieceKit.Lamps(SetPieceKit.Tunnel(length, small)).OrderBy(l => l.Along).ToArray();
            Assert.Equal(14 * SetPieceKit.Segment / SetPieceKit.LampPitch, lamps.Length);
            Assert.Equal(SetPieceKit.PortalDepth + SetPieceKit.LampFirst, lamps[0].Along, 3);
            Assert.Equal(length - SetPieceKit.PortalDepth - SetPieceKit.LampFirst, lamps[^1].Along, 3);
            for (int i = 1; i < lamps.Length; i++)
            {
                Assert.Equal(SetPieceKit.LampPitch, lamps[i].Along - lamps[i - 1].Along, 3);
                Assert.Equal(-lamps[i - 1].Across, lamps[i].Across, 3);
            }
            Assert.All(lamps, l => Assert.Equal(SetPieceKit.LampHeight, l.Y));
            Assert.All(lamps, l => Assert.Equal(SetPieceKit.Bore(small).HalfWidth - SetPieceKit.LampOff, Math.Abs(l.Across), 3));
        }
    }

    /// <summary>Each lining and mouth file's <c>lamp</c> nodes stand where <see cref="SetPieceKit.LampsOf"/> says, in order.</summary>
    [Fact]
    public void LiningFilesMarkTheirLampsWhereTheKitSays()
    {
        foreach (string model in new[] { "tunnel_lining", "tunnel_lining_small", "tunnel_lining_mouth", "tunnel_lining_mouth_small" })
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(GeneratedModels.Folder, model + ".glb.bin"));
            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
            var nodes = doc.RootElement.GetProperty("nodes").EnumerateArray()
                .Where(n => n.TryGetProperty("name", out var name) && name.GetString()!.StartsWith("lamp", StringComparison.Ordinal))
                .ToDictionary(n => n.GetProperty("name").GetString()!, n => n.GetProperty("translation").EnumerateArray().Select(v => v.GetSingle()).ToArray());
            var kit = SetPieceKit.LampsOf(model);
            Assert.Equal(kit.Count, nodes.Count);
            for (int i = 0; i < kit.Count; i++)
            {
                float[] at = nodes["lamp" + i];
                Assert.Equal(kit[i].X, at[0], 3);
                Assert.Equal(kit[i].Y, at[1], 3);
                Assert.Equal(kit[i].Z, at[2], 3);
            }
        }
        Assert.Empty(SetPieceKit.LampsOf("tunnel_portal"));
    }

    /// <summary>A 300 m dam over a V valley takes twenty modules with abutments at the ends. Its four spillway bays
    /// stand over the deepest ground, the powerhouse at the toe clear of the spillway's basin.</summary>
    [Fact]
    public void DamPutsItsSpillwayOverTheRiver()
    {
        var ground = Enumerable.Range(0, 31).Select(i => 45f - (Math.Abs((i * 10f) - 180f) * 0.3f)).ToArray();
        var pieces = SetPieceKit.Dam(300f, ground);
        var along = pieces.Where(p => p.Model.StartsWith("dam_", StringComparison.Ordinal) && p.Model != "dam_intake").ToArray();
        Assert.Equal(20, along.Length);
        Assert.Equal(new[] { 7.5f, 292.5f }, pieces.Where(p => p.Model == "dam_abutment").Select(p => p.Along));
        var spill = pieces.Where(p => p.Model.StartsWith("dam_spillway_", StringComparison.Ordinal)).Select(p => p.Along).ToArray();
        Assert.Equal(4, spill.Length);
        Assert.Contains(spill, a => Math.Abs(a - 180f) < 8f);
        Assert.Contains(pieces, p => p.Model == "dam_intake");
        var house = pieces.Single(p => p.Model == "hydro_powerhouse");
        Assert.All(spill, a => Assert.True(Math.Abs(a - house.Along) >= 7.5f + 24f));
        Assert.True(house.Across > SetPieceKit.Toe(0f));
    }

    /// <summary>A harbour's works stand clear of each other and inside its block, on the quay, the pier or the apron. Its
    /// steamers float at their waterline, clear of the quay and the pier.</summary>
    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void HarbourStandsClearOfItself(int ships, bool mirrored)
    {
        var pieces = SetPieceKit.Harbour(ships, mirrored);
        Assert.Equal(ships, pieces.Count(p => p.Model == "freighter"));
        Assert.All(pieces.Where(p => p.Model == "freighter"), p => Assert.Equal(-5f, p.Y));
        var works = pieces.Where(p => GeneratedModels.FootingOf(p.Model) != null && p.Model != "street_lamp").Select(p => (p.Model, Box: Box(p))).ToArray();
        var block = new Rect2(500f, 640f, 1048f, 790f);
        Assert.All(works, w => Assert.True(block.Encloses(w.Box), $"{w} leaves the port"));
        for (int i = 0; i < works.Length; i++)
        {
            for (int j = i + 1; j < works.Length; j++)
                Assert.False(works[i].Box.Grow(-0.1f).Intersects(works[j].Box.Grow(-0.1f)), $"{works[i]} stands in {works[j]}");
        }

        // The quay's deck, and the finger pier's with its head.
        var decks = new[] { new Rect2(512f, 960f, 1024f, 64f), new Rect2(mirrored ? 940f : 1072f, 720f, 36f, 240f) };
        Assert.All(works.Where(w => w.Model == "freighter"), s => Assert.DoesNotContain(decks, d => d.Intersects(s.Box)));

        // Nothing stands on a street, and what stands behind the quay stands on the gravel.
        var streets = pieces.Where(p => p.Model == "yard_street").Select(p => p.Heading == 0f ? new Rect2(p.Along - 16f, p.Across - 5.5f, 32f, 11f) : new Rect2(p.Along - 5.5f, p.Across - 16f, 11f, 32f)).ToArray();
        Assert.All(works, w => Assert.DoesNotContain(streets, s => s.Intersects(w.Box.Grow(-0.1f))));
        var yard = SetPieceKit.HarbourYard(mirrored);
        Assert.All(works.Where(w => w.Box.Position.Y > 1024f), w => Assert.All(new[] { w.Box.Position, w.Box.End }, c => Assert.Contains(yard, y => y.HasPoint(c))));
    }

    /// <summary>The fort's works stand inside its walls, clear of one another and of the way in through its one gate.</summary>
    [Fact]
    public void FortStandsInsideItsWalls()
    {
        var pieces = SetPieceKit.Fort();
        var middle = 0.5f * SetPieceKit.FortSize;
        Assert.All(pieces, p => Assert.True(new Rect2(Vector2.Zero, SetPieceKit.FortSize).HasPoint(new Vector2(p.Along, p.Across)), $"{p} leaves the fort's ground"));
        var shell = pieces.Where(p => p.Model is "fort_wall" or "fort_gate").Select(Box).ToArray();
        Assert.Equal(46, shell.Length);
        var gate = Assert.Single(pieces, p => p.Model == "fort_gate");
        Assert.Equal((middle.X, 0f), (gate.Along, gate.Heading));
        Assert.Equal(4, pieces.Count(p => p.Model == "fort_tower"));

        var inside = shell.Skip(1).Aggregate(shell[0], (a, b) => a.Merge(b)).Grow(-2f);
        var works = pieces.Where(p => p.Model is not ("fort_wall" or "fort_gate" or "fort_tower") && GeneratedModels.FootingOf(p.Model) != null).Select(p => (p.Model, Box: Box(p))).ToArray();
        Assert.All(works, w => Assert.True(inside.Encloses(w.Box), $"{w} stands in a wall"));
        var wayIn = new Rect2(middle.X - 5f, middle.Y - 20f, 10f, SetPieceKit.FortSize.Y - middle.Y + 20f);
        Assert.All(works, w => Assert.False(w.Box.Intersects(wayIn), $"{w} blocks the gate"));
        for (int i = 0; i < works.Length; i++)
        {
            for (int j = i + 1; j < works.Length; j++)
                Assert.False(works[i].Box.Intersects(works[j].Box), $"{works[i]} stands in {works[j]}");
        }
    }

    /// <summary>A ruin's pieces stand on its own ground, whole ground quads of it, and none stands in another.</summary>
    [Theory]
    [InlineData("mission")]
    [InlineData("temple")]
    [InlineData("grain_town")]
    [InlineData("ironworks")]
    public void ARuinsPiecesStandApart(string name)
    {
        var (size, lay) = SetPieceKit.Ruins[name];
        Assert.Equal(Vector2.Zero, size.PosMod(GeneratedWorld.MeshMetres));
        var pieces = lay().Where(p => GeneratedModels.FootingOf(p.Model) != null).Select(p => (p.Model, Box: Box(p).Grow(-0.45f))).ToArray();
        Assert.All(pieces, p => Assert.True(new Rect2(Vector2.Zero, size).Encloses(p.Box), $"{p} leaves the ruin's ground"));
        for (int i = 0; i < pieces.Length; i++)
        {
            for (int j = i + 1; j < pieces.Length; j++)
                Assert.False(pieces[i].Box.Intersects(pieces[j].Box), $"{pieces[i]} stands in {pieces[j]}");
        }
    }

    /// <summary>The debug assemblies stand by name; another name is not one.</summary>
    [Fact]
    public void AssembliesStandByName()
    {
        foreach (string name in new[] { "viaduct", "viaduct20", "viaduct30", "viaduct40", "tunnel", "tunnel_small", "dam" })
            Assert.NotNull(SetPieceKit.Assembly(name, _ => 100f));
        Assert.Equal(130f, SetPieceKit.Assembly("viaduct", _ => 100f)!.Value.Datum);
        Assert.Equal(120f, SetPieceKit.Assembly("viaduct20", _ => 100f)!.Value.Datum);
        Assert.Null(SetPieceKit.Assembly("barn", _ => 0f));
        Assert.All(SetPieceKit.Assembly("dam", _ => 0f)!.Value.Pieces.Where(p => p.Model.StartsWith("dam_block_", StringComparison.Ordinal)),
            p => Assert.Equal("dam_block_40", p.Model));
    }

    // The box a piece covers in its kit's frame, at a quarter turn: at 270 its +X runs toward -across.
    private static Rect2 Box(SetPieceKit.Piece p)
    {
        var foot = GeneratedModels.FootingOf(p.Model)!;
        var turned = new[] { new Vector2(foot.X0, foot.Z0), new Vector2(foot.X1, foot.Z1) }
            .Select(c => p.Heading switch { 90f => new Vector2(-c.Y, c.X), 180f => -c, 270f => new Vector2(c.Y, -c.X), _ => c }).ToArray();
        var low = turned[0].Min(turned[1]);
        return new Rect2(p.Along + low.X, p.Across + low.Y, turned[0].Max(turned[1]) - low);
    }
}
