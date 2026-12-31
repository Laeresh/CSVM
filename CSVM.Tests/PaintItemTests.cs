using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using CSVM.Mech3.Paint;
using CSVM.UI.Paint;
using Godot;
using Xunit;
using static CSVM.Tests.PaintProjectionTests;

namespace CSVM.Tests;

/// <summary>The editor's placed items: their fields in a file, the texels they cover, and what a drag on their frame makes of
/// them.</summary>
[Trait("Tier", "Quick")]
public class PaintItemTests
{
    private static readonly PaintTarget OnWing = new(Wing);

    private readonly PaintedPlane _plane = Plane(Fuselage());

    public static TheoryData<string, string> Bad => new()
    {
        { "at", "[1e9, 0]" }, { "at", "[1]" }, { "at", "\"x\"" }, { "size", "[0, 5]" }, { "size", "[-0.0, 5]" }, { "size", "[5, 1e-60]" }, { "size", "[5, -1e9]" }, { "size", "[5, -1e60]" }, { "turn", "[1, 2]" }, { "ink", "[0, 0, 300]" },
        { "strength", "0" }, { "strength", "1e40" }, { "text", "\"\"" }, { "text", "\"a\\u0007\"" }, { "font", "7" },
        { "view", "[0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0]" }, { "view", "[1]" }, { "eye", "null" }, { "pixels", "[0, 0]" }, { "linked", "3" },
    };

    [Fact]
    public void AnItemComesBackFromAFileAsItWas()
    {
        var picture = Halves(8, 4);
        foreach (var item in new[]
        {
            Text(picture),
            Text(picture) with { Size = new Vector2(-120.5f, 30.3f) },
            new PaintPlacing(PaintItemKind.Line) { On = new PaintTarget(Wing, "wing-l_top"), At = new Vector2(3.25f, -7.5f), Size = new Vector2(40f, 0f), Width = 9, Hardness = 30, Layer = PaintLayer.Zones, Ink = (0, 255, 0) },
            new PaintPlacing(PaintItemKind.Ellipse) { On = OnWing, At = new Vector2(30f, 20f), Size = new Vector2(12f, 9f), Turn = -1.1f, Filled = false, Width = 4, Strength = 45, Layer = PaintLayer.Shading, Ink = (255, 255, 255) },
            new PaintPlacing(PaintItemKind.Image) { View = View, At = View.Size / 2f, Size = new Vector2(80f, 40f), Image = picture },
            new PaintPlacing(PaintItemKind.Image) { On = OnWing, At = new Vector2(30f, 20f), Size = new Vector2(-80f, -40f), Image = picture },
        })
        {
            var job = new PaintJob { Name = "Test", Scale = 1 };
            var plane = job.Planes["plane"] = new PaintJobPlane();
            plane.Skins[Wing] = new PaintJobSkin(256, 64);
            plane.Items.Add(item.Write(Array.Empty<PaintPiece>()));
            var back = PaintPlacing.Read(PaintJobFile.FromZip(PaintJobFile.ToZip(job)).Planes["plane"].Items[0]);
            Assert.NotNull(back);
            Assert.Equal(item.Image?.Rgba(), back.Image?.Rgba());
            Assert.Equal(item with { Image = null }, back with { Image = null });
        }
    }

    [Theory]
    [MemberData(nameof(Bad))]
    public void AFieldThatMakesNoSenseLeavesTheItemAsADrawingAlone(string key, string value)
    {
        var item = Text(Halves(8, 4)).Write(Array.Empty<PaintPiece>());
        Assert.NotNull(PaintPlacing.Read(item));
        var data = JsonNode.Parse(item.Data!.Value.GetRawText())!;
        data[key] = JsonNode.Parse(value);
        item.Data = JsonSerializer.SerializeToElement(data);
        Assert.Null(PaintPlacing.Read(item));
        data.AsObject().Remove(key);
        item.Data = JsonSerializer.SerializeToElement(data);
        Assert.Null(PaintPlacing.Read(item));
    }

    /// <summary>A shape looks the same mirrored, so a size under zero there is a broken file.</summary>
    [Fact]
    public void AShapeHasNoSizeUnderZero()
    {
        foreach (var kind in new[] { PaintItemKind.Line, PaintItemKind.Rectangle, PaintItemKind.Ellipse })
        {
            var item = new PaintPlacing(kind) { On = OnWing, At = new Vector2(30f, 20f), Size = new Vector2(20f, 10f), Turn = 0.4f };
            Assert.Null(PaintPlacing.Read((item with { Size = new Vector2(-20f, 10f) }).Write(Array.Empty<PaintPiece>())));
            foreach (bool down in new[] { false, true })
                Assert.Equal(item with { Turn = -0.4f }, PaintPlacing.Read(item.Flipped(down).Write(Array.Empty<PaintPiece>())));
        }
    }

    [Fact]
    public void AFlippedItemShowsItsMirrorImageAboutItsMiddle()
    {
        var picture = Quarters(40);
        var skin = new PaintArea(0, 0, 256, 64);
        var middle = On(new Vector3(2f, 0f, 0f));
        foreach (float turn in new[] { 0f, 0.5f })
        {
            foreach (var item in new[]
            {
                new PaintPlacing(PaintItemKind.Image) { On = OnWing, At = new Vector2(100f, 32f), Size = new Vector2(60f, 24f), Turn = turn, Image = picture },
                new PaintPlacing(PaintItemKind.Image) { View = View, At = middle, Size = new Vector2(70f, 40f), Turn = turn, Image = picture },
            })
            {
                foreach (bool down in new[] { false, true })
                {
                    var flipped = item.Flipped(down);
                    Assert.Equal(item, flipped.Flipped(down));
                    var (was, now) = (PaintStamp.Draw(item, _plane, skin), PaintStamp.Draw(flipped, _plane, skin));
                    int seen = 0;
                    for (int i = 0; i < 16; i++)
                    {
                        var off = new Vector2(((i % 4) - 1.5f) * 0.22f * item.Size.X, ((i / 4) - 1.5f) * 0.22f * item.Size.Y).Rotated(turn);
                        var mirrored = down ? new Vector2(off.X, -off.Y) : new Vector2(-off.X, off.Y);
                        if (Colour(_plane, was, item, item.At + off) is { } before && Colour(_plane, now, item, item.At + mirrored) is { } after)
                        {
                            Assert.Equal(before, after);
                            seen++;
                        }
                    }

                    Assert.True(seen > 8, $"{seen}");
                }
            }
        }
    }

    [Fact]
    public void TheCutOfAFlippedItemStays()
    {
        var cut = new PaintClip(View, new[] { new Vector2(1f, 2f), new Vector2(30f, 2f), new Vector2(1f, 40f) });
        var item = Text(Quarters(8)) with { Clip = cut };
        Assert.Same(cut, item.Flipped(false).Clip);
        Assert.Equal(item.At, item.Flipped(true).At);
    }

    [Fact]
    public void AnImageThroughTheViewLiesAcrossBothSkinsAsItStoodOverThem()
    {
        Vector2 from = On(new Vector3(0f, 1f, 0.2f)), to = On(new Vector3(2.5f, 0f, 0.2f)), way = to - from;
        var item = new PaintPlacing(PaintItemKind.Image) { View = View, At = (from + to) / 2f, Size = new Vector2(way.Length(), 60f), Turn = way.Angle(), Image = Halves(64, 16) };
        var found = PaintStamp.Draw(item, _plane, default);
        Assert.Equal(new[] { Body, Wing }, found.Keys.Select(t => t.Skin).Order());
        for (float t = 0.05f; t < 1f; t += 0.05f)
        {
            if (MathF.Abs(t - 0.5f) < 0.06f)
                continue;
            var hit = _plane.Pick(View, from.Lerp(to, t))!.Value;
            var mask = found[hit.Target!.Value];
            int at = ((hit.Y - mask.Area.Y) * mask.Area.Width) + hit.X - mask.Area.X;
            Assert.Equal(255, mask.Amounts[at]);
            Assert.Equal(t < 0.5f ? (200, 0, 0) : (0, 0, 200), (mask.Colours![at * 3], mask.Colours[(at * 3) + 1], mask.Colours[(at * 3) + 2]));
        }
    }

    [Fact]
    public void ATurnedItemOnASkinCoversTheTexelsItsFrameHolds()
    {
        var skin = new PaintArea(0, 0, 256, 64);
        foreach (var kind in new[] { PaintItemKind.Rectangle, PaintItemKind.Image, PaintItemKind.Ellipse })
        {
            var item = new PaintPlacing(kind) { On = OnWing, At = new Vector2(100f, 30f), Size = new Vector2(60f, 20f), Turn = 0.6f, Image = kind == PaintItemKind.Image ? Halves(60, 20) : null };
            var mask = PaintStamp.Draw(item, null, skin)[OnWing];
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 256; x++)
                {
                    var on = (new Vector2(x + 0.5f, y + 0.5f) - item.At).Rotated(-item.Turn);
                    float outside = kind == PaintItemKind.Ellipse ? ((on / (item.Size / 2f)).Length() - 1f) * 10f : MathF.Max(MathF.Abs(on.X) - 30f, MathF.Abs(on.Y) - 10f);
                    int amount = mask.Area.Has(x, y) ? mask.Row(x, y)[0] : 0;
                    if (MathF.Abs(outside) > 1.5f)
                        Assert.Equal(outside < 0f ? 255 : 0, amount);
                    if (outside < -1.5f && kind == PaintItemKind.Image && MathF.Abs(on.X) > 2f)
                        Assert.Equal(on.X < 0f ? 200 : 0, mask.Colours![(((y - mask.Area.Y) * mask.Area.Width) + x - mask.Area.X) * 3]);
                }
            }
        }
    }

    [Fact]
    public void ALargePictureDrawnSmallKeepsItsMeanAndDropsTheColourUnderNoAlpha()
    {
        const int Side = 64;
        var rgba = new byte[Side * Side * 4];
        for (int i = 0; i < Side * Side; i++)
        {
            bool red = ((i % Side) + (i / Side)) % 2 == 0;
            new byte[] { red ? (byte)240 : (byte)0, red ? (byte)0 : (byte)255, 0, red ? (byte)255 : (byte)0 }.CopyTo(rgba, i * 4);
        }

        var raster = PaintRaster.Of(PaintImage.Picture(Side, Side, rgba))!;
        var (r, g, b, a) = raster.At(0.4f, 0.6f, raster.Span(new Vector2(4f, 4f)));
        Assert.Equal((240, 0, 0), (r, g, b));
        Assert.InRange(a, 126, 129);
    }

    [Fact]
    public void ADragMovesTurnsAndResizesWithTheOppositeCornerStill()
    {
        var box = new PaintPlacing(PaintItemKind.Rectangle) { At = new Vector2(50f, 40f), Size = new Vector2(30f, 20f), Turn = 0.5f };
        Assert.Equal(new Vector2(57f, 36f), PaintItemFrame.Dragged(box, PaintGrip.Body, 0, new Vector2(1f, 1f), new Vector2(8f, -3f)).At);
        var turned = PaintItemFrame.Dragged(box, PaintGrip.Turn, 0, box.At + new Vector2(0f, -30f), box.At + new Vector2(30f, 0f));
        Assert.Equal(0.5f + (MathF.PI / 2f), turned.Turn, 4);
        foreach (var kind in new[] { PaintItemKind.Rectangle, PaintItemKind.Image })
        {
            for (int corner = 0; corner < 4; corner++)
            {
                var item = box with { Kind = kind };
                var held = item.Corners()[corner];
                var still = item.Corners()[(corner + 2) % 4];
                var now = PaintItemFrame.Dragged(item, PaintGrip.Corner, corner, held, still + ((held - still) * 2f));
                Near(still, now.Corners()[(corner + 2) % 4]);
                Near(new Vector2(60f, 40f), now.Size);

            }
        }

        var line = PaintItemFrame.Between(new PaintPlacing(PaintItemKind.Line), new Vector2(10f, 10f), new Vector2(40f, 50f));
        var longer = PaintItemFrame.Dragged(line, PaintGrip.Corner, 1, new Vector2(40f, 50f), new Vector2(10f, 90f));
        Near(new Vector2(10f, 10f), longer.Ends.From);
        Near(new Vector2(10f, 90f), longer.Ends.To);
    }

    /// <summary>The held corner goes to shares of the box, counted from the corner across. It follows the mouse freely. Locked, it
    /// keeps to the proportions on the mouse's side of each edge.</summary>
    [Theory]
    [InlineData(2f, 0.5f)]
    [InlineData(-1f, 1f)]
    [InlineData(1f, -0.5f)]
    [InlineData(-0.7f, -0.7f)]
    [InlineData(-3f, 0.2f)]
    public void ACornerResizesFreelyOrLockedAndTurnsTheItemOver(float across, float down)
    {
        foreach (var kind in new[] { PaintItemKind.Rectangle, PaintItemKind.Ellipse, PaintItemKind.Image, PaintItemKind.Text })
        {
            bool mirrors = kind is PaintItemKind.Image or PaintItemKind.Text;
            foreach (var size in mirrors ? new[] { new Vector2(30f, 20f), new Vector2(-30f, 20f), new Vector2(-30f, -20f) } : new[] { new Vector2(30f, 20f) })
            {
                var item = new PaintPlacing(kind) { At = new Vector2(50f, 40f), Size = size, Turn = 0.8f };
                for (int corner = 0; corner < 4; corner++)
                {
                    Vector2 held = item.Corners()[corner], still = item.Corners()[(corner + 2) % 4];
                    var way = (held - still).Rotated(-item.Turn) * new Vector2(across, down);
                    var to = still + way.Rotated(item.Turn);
                    var free = PaintItemFrame.Dragged(item, PaintGrip.Corner, corner, held, to);
                    Near(mirrors ? size * new Vector2(across, down) : (size * new Vector2(across, down)).Abs(), free.Size);
                    Near((still + to) / 2f, free.At);
                    Assert.Contains(free.Corners(), c => c.DistanceTo(still) < 0.01f);
                    if (mirrors)
                        Near(to, free.Corners()[corner]);

                    var locked = PaintItemFrame.Dragged(item, PaintGrip.Corner, corner, held, to, locked: true);
                    Assert.Equal(1.5f, MathF.Abs(locked.Size.X / locked.Size.Y), 3);
                    Assert.Contains(locked.Corners(), c => c.DistanceTo(still) < 0.01f);
                    var side = (locked.At - still).Rotated(-item.Turn);
                    Assert.Equal((MathF.Sign(way.X), MathF.Sign(way.Y)), (MathF.Sign(side.X), MathF.Sign(side.Y)));
                    if (mirrors)
                        Assert.Equal((MathF.Sign(size.X * across), MathF.Sign(size.Y * down)), (MathF.Sign(locked.Size.X), MathF.Sign(locked.Size.Y)));

                    // Back where it began, it is the item it was.
                    var back = PaintItemFrame.Dragged(item, PaintGrip.Corner, corner, held, held, locked: true);
                    Near(size, back.Size);
                    Near(item.At, back.At);
                }
            }
        }
    }

    [Fact]
    public void ACornerOnTheOneAcrossLeavesASmallItem()
    {
        var item = new PaintPlacing(PaintItemKind.Image) { At = new Vector2(50f, 40f), Size = new Vector2(30f, -20f), Turn = 0.8f };
        foreach (bool locked in new[] { false, true })
        {
            var small = PaintItemFrame.Dragged(item, PaintGrip.Corner, 1, item.Corners()[1], item.Corners()[3], locked).Size.Abs();
            Assert.True(small.X is >= 2f and < 4f && small.Y is >= 2f and < 4f, $"{small}");
        }

        // A file can hold a flat rectangle.
        var flat = new PaintPlacing(PaintItemKind.Rectangle) { Size = new Vector2(0f, 20f) };
        Assert.True(PaintItemFrame.Dragged(flat, PaintGrip.Corner, 2, default, new Vector2(5f, 5f), locked: true).Size.IsFinite());
    }

    [Fact]
    public void AMirroredItemHasItsTurnHandleOnTopAndItsBodyInside()
    {
        foreach (var size in new[] { new Vector2(90f, 50f), new Vector2(-90f, 50f), new Vector2(90f, -50f) })
        {
            var item = new PaintPlacing(PaintItemKind.Image) { View = View, At = On(new Vector3(2f, 0f, 0f)), Size = size, Image = Halves(8, 4) };
            var frame = PaintItemFrame.On(item, View, _plane, 1f)!;
            Assert.True(frame.TurnHandle()!.Value.At.Y < item.At.Y - 25f);
            Assert.Equal((PaintGrip.Body, 0), frame.Hit(item.At + new Vector2(25f, 10f)));
            Assert.Equal((PaintGrip.Corner, 2), frame.Hit(item.At + (size / 2f)));
        }
    }

    [Fact]
    public void AnotherViewShowsTheFrameAtTheItemsPlaceAndLeadsBack()
    {
        var item = new PaintPlacing(PaintItemKind.Rectangle) { View = View, At = On(new Vector3(2f, 0f, 0f)), Size = new Vector2(90f, 50f), Turn = 0.3f };
        Assert.Equal(item.Corners(), PaintItemFrame.On(item, View, _plane, 1f)!.Corners());

        var other = Look(new Vector3(3f, 6f, 5f), new Vector3(1.5f, 0f, 0f));
        var frame = PaintItemFrame.On(item, other, _plane, 1f)!;
        Near(other.Project(_plane.Pick(View, item.At)!.Value.At)!.Value, frame.Show(new[] { item.At })![0], 0.5f);
        foreach (var point in item.Corners())
            Near(point, frame.Take(frame.Show(new[] { point })![0])!.Value, 0.1f);
        Assert.Equal((PaintGrip.Corner, 2), frame.Hit(frame.Corners()![2]));
        Assert.Equal((PaintGrip.Turn, 0), frame.Hit(frame.TurnHandle()!.Value.At));
        Assert.Equal((PaintGrip.Body, 0), frame.Hit(frame.Show(new[] { item.At })![0]));
        Assert.Null(frame.Hit(new Vector2(-500f, -500f)));
        Assert.Null(PaintItemFrame.On(item, Look(new Vector3(-6f, -5f, -3f), new Vector3(1.5f, 0.5f, 0f)), _plane, 1f));
    }

    [Fact]
    public void AJpegsSizeComesFromItsFrameHeaderAndNothingElse()
    {
        byte[] jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 2, 0xFF, 0xC4, 0, 3, 9, 0xFF, 0xC2, 0, 11, 8, 0x01, 0x02, 0x03, 0x04, 1, 0, 0, 0 };
        Assert.Equal((0x0304, 0x0102), PaintArt.JpegSize(jpeg));
        for (int length = 0; length < 22; length++)
            Assert.Null(PaintArt.JpegSize(jpeg[..length]));
        Assert.Null(PaintArt.JpegSize(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.Null(PaintArt.JpegSize(Enumerable.Repeat((byte)0xFF, 64).ToArray()));
    }

    [Fact]
    public void AnItemOnASharedSkinShowsOverACopysOwnPaintAndStepsUndoIt()
    {
        var document = Document();
        var copy = new PaintTarget(Wing, "wing-l_top");
        document.Begin(new PaintBrush(PaintLayer.Paint, 1, 2, 3) { Size = 30 });
        document.Dab(copy, 100, 30);
        document.End();
        var item = new PaintPlacing(PaintItemKind.Rectangle) { On = OnWing, At = new Vector2(100f, 30f), Size = new Vector2(20f, 20f), Ink = (9, 8, 7) };
        var made = document.Made(item, PaintStamp.Draw(item, null, new PaintArea(0, 0, 256, 64)));
        Assert.NotNull(document.Place(new[] { made }));
        foreach (var target in new[] { OnWing, copy })
            Assert.Equal((9, 8, 7), document.Pick(target, 100, 30)!.Value.Finished);

        // Reset takes the item's share of the copy and leaves the one on the shared skin.
        document.Reset(copy);
        Assert.Equal(new[] { OnWing }, document.Targets.Where(t => t.Skin == Wing));
        Assert.Equal(new[] { (Wing, (string?)null) }, document.Items.Single().Drawn.Select(d => (d.Skin, d.Surface)));
        document.Undo();
        Assert.Equal(2, document.Items.Single().Drawn.Count);
        document.Undo();
        Assert.Empty(document.Items);
        Assert.Equal((1, 2, 3), document.Pick(copy, 100, 30)!.Value.Finished);
    }

    [Fact]
    public void AnItemAloneOnASurfaceGoesWithItsCopy()
    {
        var document = Document();
        var copy = new PaintTarget(Wing, "wing-l_top");
        var item = new PaintPlacing(PaintItemKind.Ellipse) { On = copy, At = new Vector2(100f, 30f), Size = new Vector2(20f, 20f) };
        var made = document.Made(item, PaintStamp.Draw(item, null, new PaintArea(0, 0, 256, 64)));
        document.Place(new[] { made });
        Assert.Contains(copy, document.Targets);
        document.Reset(copy);
        Assert.Empty(document.Items);
        Assert.DoesNotContain(copy, document.Targets);
        document.Undo();
        Assert.Same(made, Assert.Single(document.Items));
        document.Place(Array.Empty<PaintItem>());
        Assert.DoesNotContain(copy, document.Targets);
    }

    [Fact]
    public void AHiddenItemStaysInTheJobAndOneTooManyIsRefused()
    {
        var document = Document();
        var item = new PaintPlacing(PaintItemKind.Rectangle) { On = OnWing, At = new Vector2(100f, 30f), Size = new Vector2(20f, 20f), Ink = (9, 8, 7) };
        PaintItem Made() => document.Made(item, PaintStamp.Draw(item, null, new PaintArea(0, 0, 256, 64)));
        var many = Enumerable.Range(0, PaintDocument.MostItems).Select(_ => Made()).ToArray();
        Assert.NotNull(document.Place(many[..1]));
        Assert.NotEmpty(document.Hide(many[0]));
        Assert.NotEqual((9, 8, 7), document.Pick(OnWing, 100, 30)!.Value.Finished);
        Assert.Single(document.ToPlane().Items);
        Assert.NotEmpty(document.Hide(null));
        Assert.Equal((9, 8, 7), document.Pick(OnWing, 100, 30)!.Value.Finished);
        Assert.NotNull(document.Place(many));
        Assert.Null(document.Place(many.Append(Made()).ToArray()));
        Assert.Equal(many, document.Items);
        Assert.Equal((9, 8, 7), document.Pick(OnWing, 100, 30)!.Value.Finished);
    }

    internal static PaintDocument Document()
    {
        var job = new PaintJob { Name = "Test", Scale = 1 };
        job.Planes["plane"] = new PaintJobPlane { Base = "TEST" };
        var document = new PaintDocument(job, "plane", (_, _) => new PaintBitmap
        {
            Width = 256, Height = 64, Shading = Enumerable.Repeat((byte)128, 256 * 64 * 3).ToArray(), Slot1 = new byte[256 * 64], Slot2 = new byte[256 * 64], Slot3 = new byte[256 * 64],
        });
        document.AddSkin(Wing, 256, 64);
        return document;
    }

    private static void Near(Vector2 want, Vector2 got, float within = 0.01f) => Assert.True(want.DistanceTo(got) <= within, $"{want} {got}");

    // A colour of its own in each quarter.
    private static PaintImage Quarters(int side) => PaintImage.Picture(side, side, Enumerable.Range(0, side * side)
        .SelectMany(i => new byte[] { i % side < side / 2 ? (byte)200 : (byte)0, i / side < side / 2 ? (byte)200 : (byte)0, 50, 255 }).ToArray());

    // What an item paints at a point of its view or its skin, or null where it paints less than all.
    private static (byte R, byte G, byte B)? Colour(PaintedPlane plane, IReadOnlyDictionary<PaintTarget, PaintMask> drawn, PaintPlacing item, Vector2 at)
    {
        var (target, x, y) = item.View == null ? (item.On, (int)at.X, (int)at.Y) : plane.Pick(View, at) is { Target: { } on } hit ? (on, hit.X, hit.Y) : default;
        if (target.Skin == null || !drawn.TryGetValue(target, out var mask) || !mask.Area.Has(x, y))
            return null;
        int i = ((y - mask.Area.Y) * mask.Area.Width) + x - mask.Area.X;
        return mask.Amounts[i] == 255 ? (mask.Colours![i * 3], mask.Colours[(i * 3) + 1], mask.Colours[(i * 3) + 2]) : null;
    }

    private static PaintPlacing Text(PaintImage picture) => new(PaintItemKind.Text)
    {
        View = View, Linked = true, At = new Vector2(400.1f, 300.7f), Size = new Vector2(120.5f, 30.3f), Turn = 0.7f, Layer = PaintLayer.Zones,
        Ink = (0, 0, 255), Strength = 70, Text = "Grüße 日本", Font = "No Such Font", Image = picture,
    };

    // Red on the left, blue on the right.
    private static PaintImage Halves(int width, int height) =>
        PaintImage.Picture(width, height, Enumerable.Range(0, width * height).SelectMany(i => i % width < width / 2 ? new byte[] { 200, 0, 0, 255 } : new byte[] { 0, 0, 200, 255 }).ToArray());
}
