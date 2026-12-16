using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using CSVM.Mech3;
using CSVM.UI.Paint;
using Godot;
using Xunit;
using static CSVM.Tests.PaintProjectionTests;

namespace CSVM.Tests;

/// <summary>The editor's tools on the 3D view over a synthetic plane of two textures, and the queue their projections
/// come back through.</summary>
[Trait("Tier", "Quick")]
public class PaintPlaneToolTests
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(60);
    private static readonly Vector2 OnBody = On(new Vector3(0f, 1f, 0.2f));
    private static readonly Vector2 OnWing = On(new Vector3(2.5f, 0f, 0.2f));

    private readonly PaintedPlane _plane = Plane(Fuselage());
    private readonly PaintPen _pen = new() { Ink = PaintInk.Paint, Colour = (10, 200, 90), Size = 10, Hardness = 100 };

    private enum Kind
    {
        Brush,
        Line,
        Rectangle,
        Frame,
        Ellipse,
        Ring,
    }

    [Fact]
    public void AStrokeAcrossTheSeamPaintsACopyOfBothSkinsAndUndoesInOneStep()
    {
        foreach (var kind in new[] { Kind.Brush, Kind.Line })
        {
            var document = Document();
            Drag(document, kind, OnBody, OnWing);
            for (float t = 0f; t <= 1f; t += 0.002f)
            {
                var hit = _plane.Pick(View, OnBody.Lerp(OnWing, t))!.Value;
                Assert.Equal((10, 200, 90), document.Pick(hit.Target!.Value, hit.X, hit.Y)!.Value.Finished);
            }

            Assert.Equal(new[] { Body, Wing }, document.Targets.Where(t => t.Surface != null).Select(t => t.Skin).Order());
            foreach (string skin in new[] { Body, Wing })
            {
                Assert.DoesNotContain(document.Finished(new PaintTarget(skin)).Overlay ?? Array.Empty<byte>(), b => b != 0);
            }

            document.Undo();
            Assert.False(document.CanUndo);
            Assert.DoesNotContain(document.Targets, t => t.Surface != null);
        }
    }

    [Theory]
    [InlineData((int)Kind.Rectangle)]
    [InlineData((int)Kind.Frame)]
    [InlineData((int)Kind.Ellipse)]
    [InlineData((int)Kind.Ring)]
    public void AShapeLandsWhereItStoodOverThePlane(int kind)
    {
        var document = Document();
        var (from, to) = (On(new Vector3(0.6f, 0f, -0.5f)), On(new Vector3(2.8f, 0f, -0.2f)));
        (from, to) = (from.Min(to), from.Max(to));
        Drag(document, (Kind)kind, from, to);
        var aim = Aim(document, new PaintQueue(Long));
        float half = aim.LineAt(from) / 2f;
        Vector2 middle = (from + to) / 2f, size = (to - from) / 2f;
        int on = 0, off = 0;
        for (float x = from.X - 30f; x < to.X + 30f; x += 5f)
        {
            for (float y = from.Y - 30f; y < to.Y + 30f; y += 5f)
            {
                var at = new Vector2(x, y);
                if (_plane.Pick(View, at) is not { Target: { } target } hit)
                    continue;

                // The farther of the two axes is the edge of a rectangle, the length of both an ellipse's.
                float Out(float grow) => (Kind)kind is Kind.Rectangle or Kind.Frame
                    ? MathF.Max(MathF.Abs(x - middle.X) - size.X, MathF.Abs(y - middle.Y) - size.Y) - grow
                    : (((at - middle) / (size + new Vector2(grow, grow))).Length() - 1f) * MathF.Min(size.X, size.Y);
                bool hollow = (Kind)kind is Kind.Frame or Kind.Ring;
                float outer = Out(hollow ? half : 0f), inner = hollow ? Out(-half) : 1000f;
                if (MathF.Abs(outer) < 6f || MathF.Abs(inner) < 6f)
                    continue;
                bool want = outer < 0f && inner > 0f;
                Assert.Equal(want, document.Pick(target, hit.X, hit.Y)!.Value.Finished == (10, 200, 90));
                (on, off) = want ? (on + 1, off) : (on, off + 1);
            }
        }

        Assert.True(on > 20 && off > 20, $"{on} {off}");
    }

    [Fact]
    public void AnOutlineTakesTheBrushesWidthOnThePlane()
    {
        // The wing from straight above, where a pixel is the same length everywhere.
        var view = PaintView.Of(new Transform3D(Basis.Identity, new Vector3(2f, 8f, 0f)).LookingAt(new Vector3(2f, 0f, 0f), Vector3.Forward), Projection.CreatePerspective(40f, 1.6f, 0.1f, 100f, false), new Vector2(1600f, 1000f));
        var aim = Aim(Document(), new PaintQueue(Long)) with { View = view };
        Vector2 a = view.Project(new Vector3(2f, 0f, 0f))!.Value, b = view.Project(new Vector3(2f, 0f, 0.01f))!.Value;
        Assert.Equal(aim.Radius * 2f, aim.LineAt(a) * 0.01f / a.DistanceTo(b), 3);
    }

    [Fact]
    public void AFillAndAPickWaitForTheStrokeBeforeThem()
    {
        var document = Document();
        var queue = new PaintQueue(Long);
        var gate = new ManualResetEventSlim();
        var aim = Aim(document, queue);
        document.Begin(_pen.Brush());
        aim.Project(_ =>
        {
            gate.Wait();
            return PaintProjection.Dab(_plane, View, OnWing, 0.3f, 1);
        });
        new PaintPickTool("pick", Key.None).Press(aim, OnWing);
        _pen.Colour = (1, 1, 1);
        new PaintFillTool("fill", Key.None).Press(aim, On(new Vector3(1f, 0f, 0.8f)));
        queue.Take();
        Assert.Equal((1, 1, 1), _pen.Colour);
        Assert.False(queue.IsEmpty);

        gate.Set();
        queue.Finish();
        document.End();
        Assert.Equal((10, 200, 90), _pen.Colour);
        var hit = _plane.Pick(View, On(new Vector3(3.5f, 0f, -0.8f)))!.Value;
        Assert.Equal((10, 200, 90), document.Pick(hit.Target!.Value, hit.X, hit.Y)!.Value.Finished);
    }

    [Fact]
    public void ResultsComeInOrderOnTheThreadThatTakesThem()
    {
        var queue = new PaintQueue(Long);
        var seen = new List<int>();
        int me = System.Environment.CurrentManagedThreadId, running = 0;
        for (int i = 0; i < 200; i++)
        {
            int n = i;
            queue.Add(
                _ =>
                {
                    Assert.Equal(1, Interlocked.Increment(ref running));
                    Thread.SpinWait(n % 7 * 500);
                    Interlocked.Decrement(ref running);
                    return n % 50 == 49 ? throw new InvalidOperationException("a step that fails") : new Dictionary<PaintTarget, PaintMask>();
                }, _ =>
                {
                    Assert.Equal(me, System.Environment.CurrentManagedThreadId);
                    seen.Add(n * 2);
                });
            queue.Add(() => seen.Add((n * 2) + 1));
            queue.Take();
        }

        queue.Finish();
        Assert.True(queue.IsEmpty);
        Assert.Equal(Enumerable.Range(0, 400).Where(i => i % 2 == 1 || i / 2 % 50 != 49), seen);
    }

    [Fact]
    public void AProjectionThatNeverEndsIsGivenUpAndTheDocumentsStepsStillHappen()
    {
        var queue = new PaintQueue(TimeSpan.FromMilliseconds(50));
        var never = new ManualResetEventSlim();
        var running = new ManualResetEventSlim();
        var none = new Dictionary<PaintTarget, PaintMask>();
        var done = new List<string>();
        var asked = default(CancellationToken);
        queue.Add(() => done.Add("begin"));
        queue.Add(
            stop =>
            {
                asked = stop;
                running.Set();
                never.Wait(CancellationToken.None);
                return none;
            }, _ => done.Add("lost"));
        queue.Add(_ => none, _ => done.Add("lost too"));
        queue.Add(() => done.Add("end"));
        Assert.True(running.Wait(20000));
        queue.Finish();
        Assert.Equal(new[] { "begin", "end" }, done);
        Assert.True(asked.IsCancellationRequested);

        queue.Add(_ => none, _ => done.Add("next"));
        SpinWait.SpinUntil(() =>
        {
            queue.Take();
            return queue.IsEmpty;
        }, 20000);
        Assert.Equal("next", done[^1]);
        never.Set();
    }

    private static PaintDocument Document()
    {
        var job = new PaintJob { Name = "Test", Scale = 1 };
        job.Planes["plane"] = new PaintJobPlane { Base = "TEST" };
        var document = new PaintDocument(job, "plane", (_, skin) => new PaintBitmap
        {
            Width = Skins[skin].Width,
            Height = Skins[skin].Height,
            Shading = Enumerable.Repeat((byte)128, Skins[skin].Width * Skins[skin].Height * 3).ToArray(),
            Slot1 = new byte[Skins[skin].Width * Skins[skin].Height],
            Slot2 = new byte[Skins[skin].Width * Skins[skin].Height],
            Slot3 = new byte[Skins[skin].Width * Skins[skin].Height],
        });
        foreach (var (skin, (width, height)) in Skins)
            document.AddSkin(skin, width, height);
        return document;
    }

    private PaintAim Aim(PaintDocument document, PaintQueue queue) => new(document, _pen, _plane, View, work => queue.Add(stop => work(stop), masks =>
    {
        foreach (var (target, mask) in masks)
            document.Cover(target, mask);
    }), step => queue.Add(() => step()), item => queue.Add(
        stop => PaintStamp.Draw(item, _plane, default, stop), cover => document.Place(document.Items.Append(document.Made(item, cover)).ToArray())));

    private void Drag(PaintDocument document, Kind kind, Vector2 from, Vector2 to)
    {
        PaintTool tool = kind switch
        {
            Kind.Brush => new PaintBrushTool("brush", Key.None, erases: false),
            Kind.Line => new PaintShapeTool("line", Key.None, PaintItemKind.Line),
            Kind.Rectangle or Kind.Frame => new PaintShapeTool("rectangle", Key.None, PaintItemKind.Rectangle),
            _ => new PaintShapeTool("ellipse", Key.None, PaintItemKind.Ellipse),
        };
        _pen.Filled = kind is Kind.Rectangle or Kind.Ellipse;
        var queue = new PaintQueue(Long);
        var aim = Aim(document, queue);
        if (tool.Paints)
            document.Begin(_pen.Brush());
        tool.Press(aim, from);
        for (int i = 1; i <= 10; i++)
            tool.Move(aim, from.Lerp(to, i / 10f));
        tool.Release(aim);
        queue.Finish();
        if (tool.Paints)
            document.End();
    }
}
