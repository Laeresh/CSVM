using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.UI.Paint;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>What stands behind the paint editor's flat view, over synthetic skins. That is the zoom, the pen, the
/// four views, the shapes, the UV outline and a fill's margin.</summary>
[Trait("Tier", "Quick")]
public class PaintFlatViewTests
{
    private const string Skin = "tst_wing";
    private static readonly PaintTarget Target = new(Skin);
    private static readonly PaintArea Whole = new(0, 0, 128, 64);

    [Fact]
    public void ZoomKeepsTheTexelUnderTheMouseAndAFittedPictureFollowsTheView()
    {
        var framing = new PaintFraming();
        framing.Resize(new Vector2(500f, 300f));
        framing.Open(new Vector2(1024f, 512f));
        Assert.Equal(500f * 0.96f / 1024f, framing.Zoom, 4);
        Near(new Vector2(512f, 256f), framing.ToTexel(new Vector2(250f, 150f)));

        framing.Resize(new Vector2(1000f, 600f));
        Assert.Equal(1000f * 0.96f / 1024f, framing.Zoom, 4);

        var at = new Vector2(700f, 220f);
        var texel = framing.ToTexel(at);
        framing.ZoomAt(at, 5f);
        Near(texel, framing.ToTexel(at));
        Near(at, framing.ToView(texel));
        var middle = framing.ToTexel(new Vector2(500f, 300f));
        framing.Resize(new Vector2(400f, 400f));
        Near(middle, framing.ToTexel(new Vector2(200f, 200f)));
    }

    [Fact]
    public void ZoomHasLimitsAndThePictureCannotBeLost()
    {
        var framing = new PaintFraming();
        framing.Resize(new Vector2(400f, 400f));
        framing.Open(new Vector2(256f, 256f));
        float fitted = framing.Zoom;
        framing.ZoomAt(new Vector2(10f, 10f), 1e6f);
        Assert.Equal(PaintFraming.Most, framing.Zoom);
        framing.Pan(new Vector2(1e6f, -1e6f));
        Near(new Vector2(0f, 256f), framing.ToTexel(new Vector2(200f, 200f)));
        framing.ZoomAt(new Vector2(10f, 10f), 1e-6f);
        Assert.Equal(fitted / 2f, framing.Zoom, 4);
    }

    [Fact]
    public void ThePenMakesTheBrushOfItsInk()
    {
        var pen = new PaintPen { Colour = (1, 2, 3), Size = 9999, Hardness = 50, Strength = 25 };
        Assert.Equal(PaintPen.MostSize, pen.Size);
        pen.Size = 30;
        pen.Ink = PaintInk.Zone3;
        Assert.Equal(PaintBrush.Zone(2) with { Size = 30, Hardness = 0.5, Strength = 0.25 }, pen.Brush());
        pen.Ink = PaintInk.Paint;
        Assert.Equal(new PaintBrush(PaintLayer.Paint, 1, 2, 3) with { Size = 30, Hardness = 0.5, Strength = 0.25, Erases = true }, pen.Brush(erases: true));
        pen.Ink = PaintInk.Light;
        Assert.Equal((PaintLayer.Shading, (byte)255), (pen.Brush().Layer, pen.Brush().R));
        pen.Ink = PaintInk.Dark;
        Assert.Equal((PaintLayer.Shading, (byte)0), (pen.Brush().Layer, pen.Brush().R));
    }

    [Fact]
    public void ThePickerTakesAZoneForAZoneBrushAndAColourForTheOthers()
    {
        var pick = new PaintPick((9, 8, 7), (10, 200, 0), default, default);
        var pen = new PaintPen();
        pen.Take(pick);
        Assert.Equal(PaintInk.Zone2, pen.Ink);
        pen.Take(pick with { Zones = default });
        Assert.Equal(PaintInk.Zone2, pen.Ink);
        pen.Ink = PaintInk.Dark;
        pen.Take(pick);
        Assert.Equal((PaintInk.Paint, ((byte)9, (byte)8, (byte)7)), (pen.Ink, pen.Colour));
    }

    [Fact]
    public void EachViewShowsItsLayerAlone()
    {
        var bm = Bitmap();
        Array.Fill(bm.Shading, (byte)100);
        Array.Fill(bm.Slot2, (byte)255);
        bm.Overlay = new byte[128 * 64 * 4];
        bm.HasOverlay = true;
        int at = bm.At(40, 20);
        new byte[] { 5, 6, 7, 255 }.CopyTo(bm.Overlay, at * 4);
        byte[][] colours = { new byte[] { 255, 0, 0 }, new byte[] { 0, 200, 0 }, new byte[] { 0, 0, 255 } };
        var views = new PaintViews();
        (byte, byte, byte) Shown(PaintViewKind kind, int x, int y)
        {
            byte[] rgba = PlanePainter.Tinted(views.Of(bm, kind), colours);
            int o = ((y * 128) + x) * 4;
            return (rgba[o], rgba[o + 1], rgba[o + 2]);
        }

        Assert.Same(bm, views.Of(bm, PaintViewKind.Finished));
        Assert.Equal(((byte)5, (byte)6, (byte)7), Shown(PaintViewKind.Finished, 40, 20));
        Assert.Equal(((byte)0, (byte)200, (byte)0), Shown(PaintViewKind.Zones, 40, 20));
        Assert.Equal(((byte)5, (byte)6, (byte)7), Shown(PaintViewKind.Paint, 40, 20));
        Assert.NotEqual(Shown(PaintViewKind.Paint, 1, 1), Shown(PaintViewKind.Paint, 17, 1));
        Assert.Equal(((byte)100, (byte)100, (byte)100), Shown(PaintViewKind.Surface, 40, 20));
    }

    [Fact]
    public void ShapesCoverTheirAreaWhicheverCornerCameFirst()
    {
        Assert.Equal(20 * 10, Sum(PaintShapes.Rectangle(Whole, 30, 20, 10, 10)), 1);
        Assert.Equal(20.5 * 10, Sum(PaintShapes.Rectangle(Whole, 10, 10, 30.5, 20)), 0);
        Assert.Equal((24 * 14) - (16 * 6), Sum(PaintShapes.Rectangle(Whole, 10, 10, 30, 20, 4)), 1);
        Assert.InRange(Sum(PaintShapes.Ellipse(Whole, 10, 10, 50, 40)), Math.PI * 20 * 15 * 0.99, Math.PI * 20 * 15 * 1.01);
        double ring = Math.PI * ((22 * 17) - (18 * 13));
        Assert.InRange(Sum(PaintShapes.Ellipse(Whole, 10, 10, 50, 40, 4)), ring * 0.97, ring * 1.03);
    }

    [Fact]
    public void AShapeIsCutAtTheSkinAndNoneWithoutAnAreaCovers()
    {
        Assert.Equal(5 * 6, Sum(PaintShapes.Rectangle(Whole, -10, -10, 5, 6)), 1);
        Assert.Null(PaintShapes.Rectangle(Whole, -10, -10, -5, -5));
        Assert.Null(PaintShapes.Ellipse(Whole, 10, 10, 10, 30));
        Assert.True(Sum(PaintShapes.Rectangle(Whole, 10, 10, 10, 30, 4)) > 0);
    }

    [Fact]
    public void TheOutlineLeavesTheLinesInsideAPieceOut()
    {
        var lines = PaintOutline.Of(Plane(0.25f, 0.75f), Skin);
        Assert.Equal(8, lines.Length);
        Assert.All(lines, p => Assert.True(p.X is 32f or 96f || p.Y is 0f or 64f));
        Assert.DoesNotContain(lines.Chunk(2), l => l[0].X != l[1].X && l[0].Y != l[1].Y);
        Assert.Empty(PaintOutline.Of(Plane(0.25f, 0.75f), "tst_other"));
    }

    [Fact]
    public void TheOutlineOfATextureThatRepeatsComesBackInsideTheSkin()
    {
        var lines = PaintOutline.Of(Plane(0.5f, 1.5f), Skin);
        Assert.All(lines, p => Assert.True(p.X is >= -0.01f and <= 128.01f && p.Y is >= -0.01f and <= 64.01f));
        Assert.Contains(lines.Chunk(2), l => l.All(p => Math.Abs(p.X - 64f) < 0.01f));
    }

    /// <summary>The island lies on the columns 32 to 95, so its margin is the 8 on each side.</summary>
    [Theory]
    [InlineData(60)]
    [InlineData(28)]
    public void AFillTakesTheMarginAndNothingBeyond(int from)
    {
        var plane = Plane(0.25f, 0.75f);
        var doc = Document();
        doc.Begin(new PaintBrush(PaintLayer.Paint, 9, 9, 9));
        plane.Fill(doc, Target, from, 30, 10);
        doc.End();
        for (int x = 0; x < 128; x++)
        {
            Assert.Equal(x is >= 24 and < 104 ? 255 : 0, doc.Pick(Target, x, 30)!.Value.Paint.A);
        }
    }

    [Fact]
    public void AFillStopsAtAnotherColourAndTheMarginFollowsIt()
    {
        var plane = Plane(0.25f, 0.75f);
        var doc = Document();
        doc.Begin(new PaintBrush(PaintLayer.Paint, 200, 0, 0));
        doc.Cover(Target, PaintShapes.Rectangle(Whole, 24, 32, 104, 64)!);
        doc.End();
        doc.Begin(new PaintBrush(PaintLayer.Paint, 9, 9, 9));
        plane.Fill(doc, Target, 60, 10, 10);
        doc.End();
        Assert.Equal((9, 9), (doc.Pick(Target, 25, 10)!.Value.Finished.R, doc.Pick(Target, 60, 31)!.Value.Finished.R));
        Assert.Equal((200, 200), (doc.Pick(Target, 25, 50)!.Value.Finished.R, doc.Pick(Target, 60, 32)!.Value.Finished.R));
        Assert.Empty(plane.Fill(doc, Target, 2, 10, 10));
    }

    private static double Sum(PaintMask? mask) => mask!.Amounts.Sum(a => a / 255.0);

    private static void Near(Vector2 wanted, Vector2 got) => Assert.True(wanted.DistanceTo(got) < 0.01f, $"{got}, wanted {wanted}");

    private static PaintBitmap Bitmap() => new()
    {
        Width = 128,
        Height = 64,
        Shading = new byte[128 * 64 * 3],
        Slot1 = new byte[128 * 64],
        Slot2 = new byte[128 * 64],
        Slot3 = new byte[128 * 64],
    };

    private static PaintDocument Document()
    {
        var job = new PaintJob { Name = "Test", Scale = 1 };
        job.Planes["player_test"] = new PaintJobPlane();
        var doc = new PaintDocument(job, "player_test", (_, _) => Bitmap());
        doc.AddSkin(Skin, 128, 64);
        return doc;
    }

    // One rectangle that takes the texture from left to right and its whole height.
    private static PaintedPlane Plane(float left, float right)
    {
        Vector3 at = new(1f, 0f, 0f), down = new(0f, 0f, 2f), along = new(4f, 0f, 0f);
        Vector2 a = new(left, 0f), b = new(left, 1f), c = new(right, 1f), d = new(right, 0f);
        var drawn = new[]
        {
            new PaintTriangle(at, at + down, at + down + along, a, b, c, "/body", false),
            new PaintTriangle(at, at + down + along, at + along, a, c, d, "/body", false),
        }.Select(t => new DrawnTriangle(t, t, Skin)).ToList();
        return new PaintedPlane(drawn, _ => SkinSurfaces.Divide(drawn.Select(d => d.Rest).ToList()), new Dictionary<string, (int, int)> { [Skin] = (128, 64) });
    }
}
