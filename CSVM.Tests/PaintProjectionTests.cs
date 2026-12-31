using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CSVM.Mech3.Paint;
using CSVM.UI.Hangar;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Painting through the view over synthetic planes: which texels of which surface a brush or an outline
/// reaches. Every check compares with the same question asked of one point at a time.</summary>
[Trait("Tier", "Quick")]
public class PaintProjectionTests
{
    internal const string Body = "tst_body";
    internal const string Wing = "tst_wing";
    internal static readonly Dictionary<string, (int Width, int Height)> Skins = new() { [Body] = (128, 128), [Wing] = (256, 64) };

    // From above and the side, so both the body's side and the wing's top are seen.
    internal static readonly PaintView View = Look(new Vector3(6f, 5f, 3f), new Vector3(1.5f, 0.5f, 0f));

    [Fact]
    public void APieceOfAStrokeHandsOverOnlyWhatItAdds()
    {
        var plane = Plane(Fuselage());
        Vector2 from = On(new Vector3(1.5f, 0f, 0.2f)), to = On(new Vector3(2.5f, 0f, 0.2f));
        var past = new PaintPast();
        int Texels(Vector2 a, Vector2 b) => PaintProjection.Stroke(plane, View, new[] { a, b }, 0.4f, 0.8, past).Values.Sum(m => m.Amounts.Count(v => v != 0));
        int whole = Texels(from, from), step = Texels(from, from.MoveToward(to, 2f));
        Assert.InRange(step, 1, whole / 3);
        Assert.Equal(0, Texels(from, from));
        Assert.Equal(0, Texels(from.MoveToward(to, 2f), from));
    }

    [Fact]
    public void AStrokeFromTheBodyToTheWingCoversBothSkinsUpToTheirSeam()
    {
        var plane = Plane(Fuselage());
        Vector2 from = On(new Vector3(0f, 1f, 0.2f)), to = On(new Vector3(2.5f, 0f, 0.2f));
        var found = PaintProjection.Stroke(plane, View, from, to, 0.15f, 1);

        Assert.Equal(new[] { Body, Wing }, found.Keys.Select(t => t.Skin).Order());
        var skins = new HashSet<string>();
        for (float t = 0f; t <= 1f; t += 0.002f)
        {
            var hit = plane.Pick(View, from.Lerp(to, t))!.Value;
            skins.Add(hit.Target!.Value.Skin);
            Assert.Equal(255, At(found[hit.Target!.Value], hit.X, hit.Y));
        }

        Assert.Equal(2, skins.Count);
        foreach (var away in new[] { new Vector3(1.5f, 0f, 0.9f), new Vector3(0f, 0.3f, 0.8f), new Vector3(0f, 1.8f, 0.2f) })
            Assert.Equal(0, Amount(plane, found, away));
    }

    [Fact]
    public void ADabKeepsItsSizeOnTheSurfaceAtAnyDistance()
    {
        var plane = Plane(Fuselage());
        var at = new Vector3(1.5f, 0f, 0f);
        foreach (float far in new[] { 3f, 12f })
        {
            var view = Look(at + new Vector3(0f, far, 0.1f), at);
            var mask = PaintProjection.Dab(plane, view, view.Project(at)!.Value, 0.25f, 1).Single().Value;
            double area = mask.Amounts.Sum(a => a / 255.0) * (4.0 / 256) * (2.0 / 64);
            Assert.InRange(area, Math.PI * 0.25 * 0.25 * 0.95, Math.PI * 0.25 * 0.25 * 1.08);
        }
    }

    [Fact]
    public void ABentOutlineCoversExactlyTheSeenTexelsInsideIt()
    {
        // A plate over part of the wing hides some of it, and the outline's notch leaves some out.
        var plane = Plane(Fuselage().Concat(Quad(string.Empty, new(1f, 0.5f, -0.4f), new(0f, 0f, 0.8f), new(0.8f, 0f, 0f))));
        var view = Look(new Vector3(2f, 8f, 0.5f), new Vector3(2f, 0f, 0f));
        Vector2 P(float x, float z) => view.Project(new Vector3(x, 0f, z))!.Value;
        var outline = new[] { P(0.5f, -0.8f), P(3.5f, -0.8f), P(3.5f, 0.8f), P(2.6f, -0.2f), P(0.5f, 0.8f) };
        var mask = PaintProjection.Polygon(plane, view, outline).Single(m => m.Key.Skin == Wing).Value;

        int inside = 0, hidden = 0;
        for (int y = 0; y < 64; y++)
        {
            for (int x = 0; x < 256; x++)
            {
                var at = new Vector3((x + 0.5f) / 64f, 0f, ((y + 0.5f) / 32f) - 1f);
                var on = view.Project(at)!.Value;
                bool within = Inside(outline, on), seen = plane.Pick(view, on)!.Value.Target != null;
                if (outline.Select((p, i) => Off(on, p, outline[(i + 1) % outline.Length])).Min() < 8f)
                    continue;
                Assert.Equal(within && seen ? 255 : 0, At(mask, x, y));
                inside += within && seen ? 1 : 0;
                hidden += within && !seen ? 1 : 0;
            }
        }

        Assert.True(inside > 1000 && hidden > 100, $"{inside} {hidden}");
    }

    [Fact]
    public void AHoleInAnOutlineStaysBareAndItsEdgesMeetNothing()
    {
        var plane = Plane(Fuselage());
        var view = Look(new Vector3(2f, 8f, 0.1f), new Vector3(2f, 0f, 0f));
        Vector2[] Box(float x, float z) => new[] { new Vector3(2f - x, 0f, -z), new Vector3(2f + x, 0f, -z), new Vector3(2f + x, 0f, z), new Vector3(2f - x, 0f, z) }
            .Select(p => view.Project(p)!.Value).ToArray();
        var mask = PaintProjection.Polygon(plane, view, Box(1.5f, 0.8f), hole: Box(1f, 0.4f)).Single(m => m.Key.Skin == Wing).Value;
        for (int x = 0; x < 256; x++)
        {
            for (int y = 0; y < 64; y++)
            {
                float far = MathF.Abs(((x + 0.5f) / 64f) - 2f), side = MathF.Abs(((y + 0.5f) / 32f) - 1f);
                if (MathF.Abs(far - 1.5f) < 0.05f || MathF.Abs(far - 1f) < 0.05f || MathF.Abs(side - 0.8f) < 0.05f || MathF.Abs(side - 0.4f) < 0.05f)
                    continue;
                Assert.Equal(far < 1.5f && side < 0.8f && !(far < 1f && side < 0.4f) ? 255 : 0, At(mask, x, y));
            }
        }
    }

    [Fact]
    public void PaintAndPicksGoThroughTheHolesOfACutout()
    {
        // Its left half is open, its right half solid.
        var frame = Quad("tst_frame", new(1f, 0.5f, -1f), new(0f, 0f, 2f), new(2f, 0f, 0f))
            .Select(d => d with { Holes = new PaintHoles(2, 1, new[] { true, false }) });
        var plane = Plane(Fuselage().Concat(frame));
        var view = Look(new Vector3(2f, 20f, 0.1f), new Vector3(2f, 0f, 0f));
        Vector2 open = view.Project(new Vector3(1.5f, 0f, 0f))!.Value, solid = view.Project(new Vector3(2.5f, 0f, 0f))!.Value;

        Assert.Equal(Wing, plane.Pick(view, open)!.Value.Target!.Value.Skin);
        Assert.Null(plane.Pick(view, solid)!.Value.Target);
        Assert.NotEmpty(PaintProjection.Dab(plane, view, open, 0.2f, 1));
        Assert.Empty(PaintProjection.Dab(plane, view, solid, 0.1f, 1));
    }

    [Fact]
    public void AFaceThatShowsOneLineOfItsTextureTakesPaint()
    {
        var plane = Plane(Quad(Wing, new(0f, 0f, 0f), new(0f, 0f, 2f), new(2f, 0f, 0f)).Select(d =>
            d with { At = Line(d.At), Rest = Line(d.Rest) }));
        var view = Look(new Vector3(1f, 5f, 1.1f), new Vector3(1f, 0f, 1f));
        var hit = plane.Pick(view, view.Size / 2f)!.Value;
        var mask = PaintProjection.Dab(plane, view, view.Size / 2f, 0.2f, 1).Single().Value;

        Assert.Equal(255, At(mask, hit.X, hit.Y));
        Assert.Equal(0, At(mask, hit.X + 40, hit.Y));

        static PaintTriangle Line(PaintTriangle t) => t with { Ua = new(t.Ua.X, 0.3f), Ub = new(t.Ub.X, 0.3f), Uc = new(t.Uc.X, 0.3f) };
    }

    [Fact]
    public void APieceOfAStrokeOverAHalfHiddenSliverAddsUpToTheWholeStroke()
    {
        static PaintTriangle Line(PaintTriangle t) => t with { Ua = new(t.Ua.X, 0.3f), Ub = new(t.Ub.X, 0.3f), Uc = new(t.Uc.X, 0.3f) };
        var plane = Plane(Quad(Wing, new(0f, 0f, 0f), new(0f, 0f, 2f), new(2f, 0f, 0f)).Select(d => d with { At = Line(d.At), Rest = Line(d.Rest) })
            .Concat(Quad(Body, new(0.6f, 0.3f, 0.5f), new(0f, 0f, 1f), new(0.5f, 0f, 0f))));
        var view = Look(new Vector3(1f, 5f, 1.1f), new Vector3(1f, 0f, 1f));
        var way = Enumerable.Range(0, 9).Select(i => view.Project(new Vector3(0.2f + (0.2f * i), 0f, 0.4f + (0.1f * i)))!.Value).ToArray();
        var past = new PaintPast();
        var (whole, pieces) = (new Dictionary<(PaintTarget, int, int), byte>(), new Dictionary<(PaintTarget, int, int), byte>());
        for (int i = 1; i < way.Length; i++)
        {
            Add(whole, PaintProjection.Stroke(plane, view, way[i - 1], way[i], 0.4f, 0.3));
            Add(pieces, PaintProjection.Stroke(plane, view, new[] { way[i - 1], way[i] }, 0.4f, 0.3, past));
        }

        Assert.Equal(whole.OrderBy(t => t.Key.ToString()), pieces.OrderBy(t => t.Key.ToString()));
        Assert.Contains(whole, t => t.Key.Item1.Skin == Wing);
        Assert.Empty(PaintProjection.Stroke(plane, view, way, 0.4f, 0.3, past));

        static void Add(Dictionary<(PaintTarget, int, int), byte> to, IReadOnlyDictionary<PaintTarget, PaintMask> masks)
        {
            foreach (var (target, mask) in masks)
            {
                for (int y = mask.Area.Y; y < mask.Area.Y + mask.Area.Height; y++)
                {
                    for (int x = mask.Area.X; x < mask.Area.X + mask.Area.Width; x++)
                    {
                        if (At(mask, x, y) is > 0 and var amount)
                            to[(target, x, y)] = (byte)Math.Max(amount, to.GetValueOrDefault((target, x, y)));
                    }
                }
            }
        }
    }

    [Fact]
    public void TheMarginRunsPastAnIslandAndStopsAtTheNextOne()
    {
        // Two plates far apart whose islands lie three texels from each other.
        var plane = Plane(Quad(Wing, new(0f, 0f, 0f), new(0f, 0f, 1f), new(1f, 0f, 0f), 0f, 100f / 256)
            .Concat(Quad(Wing, new(5f, 0f, 0f), new(0f, 0f, 1f), new(1f, 0f, 0f), 103f / 256, 200f / 256)), divide: false);
        var view = Look(new Vector3(0.5f, 5f, 0.6f), new Vector3(0.5f, 0f, 0.5f));
        Vector2 P(float x, float z) => view.Project(new Vector3(x, 0f, z))!.Value;
        var all = PaintProjection.Polygon(plane, view, new[] { P(-1f, -1f), P(2f, -1f), P(2f, 2f), P(-1f, 2f) }).Single();

        Assert.Equal(new PaintTarget(Wing), all.Key);
        Assert.Equal(255, At(all.Value, 99, 30));
        Assert.Equal(255, At(all.Value, 100, 30));
        Assert.Equal(0, At(all.Value, 102, 30));
        Assert.Equal(0, At(all.Value, 103, 30));

        var island = plane.Island(all.Key, 50, 30)!;
        Assert.Equal((255, 0), (At(island, 100, 30), At(island, 103, 30)));
        var other = plane.Island(all.Key, 150, 30)!;
        Assert.Equal(255, At(other, 200 + PaintSheet.Margin - 1, 30));
        Assert.Equal(0, At(other, 200 + PaintSheet.Margin, 30));
        Assert.Null(plane.Island(all.Key, 250, 30));
    }

    [Fact]
    public void IslandsThatTouchInTheTextureAreOneOnlyWhereTheyMeetOnThePlane()
    {
        foreach (float gap in new[] { 0f, 2f })
        {
            var plane = Plane(Quad(Wing, new(0f, 0f, 0f), new(0f, 0f, 1f), new(1f, 0f, 0f), 0f, 0.5f)
                .Concat(Quad(Wing, new(1f + gap, 0f, 0f), new(0f, 0f, 1f), new(1f, 0f, 0f), 0.5f, 1f)), divide: false);
            Assert.Equal(gap == 0f ? 255 : 0, At(plane.Island(new PaintTarget(Wing), 10, 10)!, 200, 10));
        }
    }

    [Fact]
    public void PaintStaysOnItsSurfaceUnlessTheSkinIsLinked()
    {
        var plane = Plane(Wings());
        var view = Look(new Vector3(2.5f, 6f, 1.1f), new Vector3(2.5f, 0f, 1f));
        var own = PaintProjection.Dab(plane, view, view.Size / 2f, 0.3f, 1).Single();
        var linked = PaintProjection.Dab(plane, view, view.Size / 2f, 0.3f, 1, linked: true).Single();

        Assert.Equal((Wing, true, null), (own.Key.Skin, own.Key.Surface != null, linked.Key.Surface));
        Assert.Equal(own.Value.Amounts.Sum(a => (long)a), linked.Value.Amounts.Sum(a => (long)a));
    }

    [Fact]
    public void EveryPlaceThatShowsATexelIsFound()
    {
        var plane = Plane(Wings());
        var view = Look(new Vector3(2.5f, 6f, 1.1f), new Vector3(2.5f, 0f, 1f));
        var hit = plane.Pick(view, view.Size / 2f)!.Value;
        var area = new PaintArea(hit.X - 4, hit.Y - 4, 8, 8);

        Assert.Equal(2, plane.Places(Wing, area).Count);
        var other = plane.Places(Wing, area, hit).Single();
        Assert.NotEqual(hit.Target, other.Target);
        Assert.All(other.Pieces.SelectMany(p => p), p => Assert.InRange(p.DistanceTo(new Vector3(-hit.At.X, hit.At.Y, hit.At.Z)), 0f, 0.2f));
        Assert.Equal(64.0 / (256 * 64) * 8, other.Pieces.Sum(Area), 4);

        static double Area(Vector3[] p) => Enumerable.Range(1, p.Length - 2).Sum(i => (p[i] - p[0]).Cross(p[i + 1] - p[0]).Length() / 2.0);
    }

    [Fact]
    public void APlaceBesideTheAreaInTheTextureIsNone()
    {
        // The tail shows the texture's next half, so the area reaches into it and the surface under the mouse does not.
        var plane = Plane(Quad(Wing, new(1f, 0f, 0f), new(0f, 0f, 2f), new(4f, 0f, 0f), right: 0.5f)
            .Concat(Quad(Wing, new(-5f, 0f, 0f), new(0f, 0f, 2f), new(4f, 0f, 0f), left: 0.5f))
            .Select(d => Named(d, d.At.A.X > 0f ? "/rightwing" : "/tail")));
        var hit = plane.Pick(View, On(new Vector3(4.9f, 0f, 1f)))!.Value;
        var area = new PaintArea(hit.X - 12, hit.Y - 12, 24, 24);

        Assert.Equal(2, plane.Places(Wing, area).Count);
        Assert.Empty(plane.Places(Wing, area, hit));
        Assert.Equal(8, PaintOutline.On(plane, hit.Target!.Value).Length);

        static DrawnTriangle Named(DrawnTriangle d, string path) => d with { At = d.At with { Path = path }, Rest = d.At with { Path = path } };
    }

    [Fact]
    public void ACancelledProjectionEnds()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => PaintProjection.Dab(Plane(Fuselage()), View, On(new Vector3(1f, 0f, 0f)), 0.3f, 1, cancel: cancel.Token));
    }

    [Fact]
    public void ManyThreadsGetTheSameAnswer()
    {
        var plane = Plane(Fuselage());
        byte[] Ask() => PaintProjection.Stroke(plane, View, On(new Vector3(0f, 1f, 0f)), On(new Vector3(3f, 0f, 0f)), 0.2f, 0.5)
            .OrderBy(f => f.Key.Skin).SelectMany(f => f.Value.Amounts).ToArray();
        var answers = new byte[16][];
        Parallel.For(0, answers.Length, i => answers[i] = Ask());
        Assert.All(answers, a => Assert.Equal(answers[0], a));
    }

    [Fact]
    public void ACircleThroughTheLongLensStaysRoundOnALeaningSide()
    {
        // The wing leans towards the eye at one end, which a near eye shows larger.
        var plane = Plane(Quad(Wing, new(0f, 0f, -1f), new(0f, 0f, 2f), new(3.2f, 2.4f, 0f)));
        foreach (var (view, round) in new[] { (Far(new Vector3(1.6f, 1.2f, 0f)), true), (Look(new Vector3(1.6f, 11.2f, 0.01f), new Vector3(1.6f, 1.2f, 0f)), false) })
        {
            float scale = view.PixelsPerMetre(new Vector3(1.6f, 1.2f, 0f));
            var circle = Enumerable.Range(0, 64).Select(i => (view.Size / 2f) + (Vector2.FromAngle(MathF.Tau * i / 64f) * 0.8f * scale)).ToArray();
            var mask = PaintProjection.Polygon(plane, view, circle).Single().Value;
            var painted = Enumerable.Range(0, 256 * 64).Where(i => At(mask, i % 256, i / 256) >= 128).ToArray();

            // In metres: along the lean as it shows from above, and across it.
            float low = painted.Min(i => i % 256) / 80f, high = (painted.Max(i => i % 256) + 1) / 80f, wide = (painted.Max(i => i / 256) - painted.Min(i => i / 256) + 1) / 32f;
            float egg = (high - 1.6f) / (1.6f - low);
            Assert.Equal(round, MathF.Abs(egg - 1f) < 0.02f && MathF.Abs(((high - low) / wide) - 1f) < 0.03f);
        }
    }

    [Fact]
    public void AFarEyeLooksThroughNoSeamAndPicksWhatItShows()
    {
        // Points of the wing behind the very seams of a plate of small uneven faces.
        const int Side = 24, Points = 1000, Rounds = 6;
        const float Span = 0.083f;
        var random = new Random(3);
        float Some(float most) => (float)random.NextDouble() * most;
        int open = 0, missed = 0;
        for (int round = 0; round < Rounds; round++)
        {
            var eye = new Vector3(1.7f, 0.1f, 0.2f) + (new Vector3(Some(1f) - 0.5f, 3f, Some(1f) - 0.5f).Normalized() * 320f);
            var p = new Vector3[Side + 1, Side + 1];
            for (int i = 0; i <= Side; i++)
            {
                for (int j = 0; j <= Side; j++)
                    p[i, j] = new Vector3(0.7f + ((i + Some(0.5f)) * Span), 0.5f + Some(0.05f), -1f + ((j + Some(0.5f)) * Span));
            }

            DrawnTriangle Face(Vector3 a, Vector3 b, Vector3 c) => new(new PaintTriangle(a, b, c, default, default, default, "/plate", true), default, string.Empty);
            var plate = from i in Enumerable.Range(0, Side) from j in Enumerable.Range(0, Side) from d in new[] { Face(p[i, j], p[i, j + 1], p[i + 1, j + 1]), Face(p[i, j], p[i + 1, j + 1], p[i + 1, j]) } select d;
            var plane = Plane(Fuselage().Concat(plate), divide: false);
            for (int k = 0; k < Points; k++)
            {
                int i = random.Next(1, Side - 1), j = random.Next(1, Side - 1);
                var seam = p[i, j].Lerp(random.Next(3) switch { 0 => p[i + 1, j + 1], 1 => p[i, j + 1], _ => p[i + 1, j] }, Some(1f));
                double along = eye.Y / ((double)eye.Y - seam.Y);
                var at = new System.Numerics.Vector3((float)(eye.X + ((seam.X - (double)eye.X) * along)), 0f, (float)(eye.Z + ((seam.Z - (double)eye.Z) * along)));
                open += PaintProjection.Seen(plane, eye.Plain(), at) ? 1 : 0;

                // What hides a patch's corner is among the faces said to hide some of it.
                var patch = new[] { at, at + new System.Numerics.Vector3(0f, 0f, 0.04f), at + new System.Numerics.Vector3(0.04f, 0f, 0.04f), at + new System.Numerics.Vector3(0.04f, 0f, 0f) };
                var between = new List<int>();
                plane.Tree.Between(eye.Plain(), patch, System.Numerics.Vector3.UnitY, between);
                var (from, ray) = PaintProjection.Way(eye.Plain(), at + new System.Numerics.Vector3(1e-4f, 0f, 1e-4f));
                missed += Enumerable.Range(0, plane.Faces.Length).Except(between).Count(f => plane.Tree.Hides(f, from, ray, 0.999f));
            }
        }

        Assert.True(open < Points * Rounds / 500 && missed == 0, $"{open} seams open, {missed} faces missed");

        var wing = Plane(Fuselage());
        var view = Far(new Vector3(1.8f, 0f, 0f));
        for (int i = 0; i < 200; i++)
        {
            var on = new Vector2((i * 37 % 160 * 10f) + 3.3f, (i * 53 % 100 * 10f) + 4.7f);
            if (wing.Pick(view, on) is { } hit)
                Assert.InRange(view.Project(hit.At)!.Value.DistanceTo(on), 0f, 0.05f);
        }
    }

    // Straight from above through the lens the editor looks at a side with.
    internal static PaintView Far(Vector3 at)
    {
        float lens = MathF.Tan(Mathf.DegToRad(15f)) * HangarPreviewCamera.LongLens;
        var (yaw, pitch) = HangarPreviewCamera.Aim(HangarPreviewSide.Top);
        var camera = new HangarPreviewCamera { Still = true };
        camera.Orbit(yaw - camera.Yaw, pitch);
        return PaintView.Of(new Transform3D(camera.Axes, at + (camera.Back * 320f)), Projection.CreatePerspective(Mathf.RadToDeg(2f * MathF.Atan(lens)), 1.6f, 306f, 334f, false), new Vector2(1600f, 1000f));
    }

    internal static Vector2 On(Vector3 at) => View.Project(at)!.Value;

    internal static PaintedPlane Plane(IEnumerable<DrawnTriangle> drawn, bool divide = true)
    {
        var all = drawn.ToList();
        return new PaintedPlane(all, t => divide ? SkinSurfaces.Divide(all.Where(d => d.Texture == t).Select(d => d.Rest).ToList()) : null, Skins);
    }

    // The body's side at x = 0, 2 m high and deep, and a wing that leaves it at its foot, 4 m wide.
    internal static IEnumerable<DrawnTriangle> Fuselage() => Quad(Body, new(0f, 0f, -1f), new(0f, 2f, 0f), new(0f, 0f, 2f))
        .Concat(Quad(Wing, new(0f, 0f, -1f), new(0f, 0f, 2f), new(4f, 0f, 0f)));

    internal static PaintView Look(Vector3 from, Vector3 to) =>
        PaintView.Of(new Transform3D(Basis.Identity, from).LookingAt(to, Vector3.Up), Projection.CreatePerspective(40f, 1.6f, 0.1f, 100f, false), new Vector2(1600f, 1000f));

    // A rectangle that faces `down` x `along`, its texture running along U from left to right.
    internal static IEnumerable<DrawnTriangle> Quad(string texture, Vector3 at, Vector3 down, Vector3 along, float left = 0f, float right = 1f)
    {
        Vector2 a = new(left, 0f), b = new(left, 1f), c = new(right, 1f), d = new(right, 0f);
        foreach (var t in new[]
        {
            new PaintTriangle(at, at + down, at + down + along, a, b, c, "/body", false),
            new PaintTriangle(at, at + down + along, at + along, a, c, d, "/body", false),
        })
        {
            yield return new DrawnTriangle(t, t, texture);
        }
    }

    // Two wings with one texture between them, mirrored about x = 0.
    internal static IEnumerable<DrawnTriangle> Wings()
    {
        var right = Quad(Wing, new(1f, 0f, 0f), new(0f, 0f, 2f), new(4f, 0f, 0f)).Select(d => d.At with { Path = "/rightwing" }).ToList();
        var mirror = new Transform3D(Basis.FromScale(new Vector3(-1f, 1f, 1f)), Vector3.Zero);
        return right.Concat(right.Select(t => t.Placed(mirror) with { Path = "/leftwing" })).Select(t => new DrawnTriangle(t, t, Wing));
    }

    // The coverage the plane shows at a point, whichever skin is there.
    private static int Amount(PaintedPlane plane, IReadOnlyDictionary<PaintTarget, PaintMask> found, Vector3 at)
    {
        var hit = plane.Pick(View, On(at))!.Value;
        Assert.InRange(hit.At.DistanceTo(at), 0f, 0.01f);
        return found.TryGetValue(hit.Target!.Value, out var mask) ? At(mask, hit.X, hit.Y) : 0;
    }

    private static int At(PaintMask mask, int x, int y) => mask.Area.Has(x, y) ? mask.Row(x, y)[0] : 0;

    private static float Off(Vector2 p, Vector2 a, Vector2 b) =>
        p.DistanceTo(a + ((b - a) * Math.Clamp((p - a).Dot(b - a) / (b - a).LengthSquared(), 0f, 1f)));

    // Whether a point is inside, by the turns the outline makes around it.
    private static bool Inside(Vector2[] outline, Vector2 p)
    {
        float turn = 0f;
        for (int i = 0; i < outline.Length; i++)
            turn += (outline[i] - p).AngleTo(outline[(i + 1) % outline.Length] - p);
        return MathF.Abs(turn) > 3f;
    }
}
