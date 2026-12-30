using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Paint;
using Godot;
using Xunit;
using static CSVM.Tests.PaintProjectionTests;

namespace CSVM.Tests;

/// <summary>The brushes for rivets, panel lines, wear and smoothing over a synthetic plane of two textures. The wing's texels
/// are twice as long one way as the other.</summary>
[Trait("Tier", "Quick")]
public class PaintDetailTests
{
    private const string PlaneNode = "plane";
    private static readonly PaintBrush Shade = new(PaintLayer.Shading, 255, 255, 255);
    private static readonly PaintBrush Free = new(PaintLayer.Paint);

    // The painted sizes at 1x, for two metres of the body and four by two of the wing.
    private static readonly Dictionary<string, (int Width, int Height)> Sizes = new() { [Body] = (32, 32), [Wing] = (64, 16) };

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void ARowOfRivetsKeepsItsSpacingInMetresOverASeam(int scale)
    {
        var plane = At(scale);
        Vector2 from = On(new Vector3(0f, 1.2f, 0.2f)), to = On(new Vector3(3f, 0f, 0.2f));
        const float Spacing = 0.4f;

        // The way the mouse takes, with the metres gone at each point.
        var way = new List<(Vector3 At, float Gone)>();
        for (int i = 0; i <= 4000; i++)
        {
            var at = plane.Pick(View, from.Lerp(to, i / 4000f))!.Value.At;
            way.Add((at, way.Count == 0 ? 0f : way[^1].Gone + way[^1].At.DistanceTo(at)));
        }

        var detail = new PaintDetail(PaintDetailKind.Rivets, 0.1f, Spacing);
        var document = Document(scale);
        document.Begin(Shade);
        for (int i = 0; i < 7; i++)
        {
            Put(document, PaintProjection.Stroke(plane, View, from.Lerp(to, i / 7f), from.Lerp(to, (i + 1) / 7f), detail));
        }

        document.End();
        int heads = 0;
        foreach (float gone in Enumerable.Range(0, (int)(way[^1].Gone / Spacing) + 1).Select(i => i * Spacing))
        {
            var head = plane.Pick(View, View.Project(way.First(w => w.Gone >= gone - 1e-4f).At)!.Value)!.Value;
            Assert.True(Grey(document, head.Target!.Value, head.X, head.Y) > 150, $"no rivet at {gone} m");
            heads++;
        }

        for (float gone = Spacing / 2f; gone < way[^1].Gone; gone += Spacing)
        {
            var bare = plane.Pick(View, View.Project(way.First(w => w.Gone >= gone).At)!.Value)!.Value;
            Assert.InRange(Grey(document, bare.Target!.Value, bare.X, bare.Y), scale == 1 ? 115 : 128, 128);
        }

        Assert.True(heads >= 9 && document.Targets.Count(t => t.Surface != null) == 2, $"{heads} heads");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void FromTheFlatViewARowHasTheSameSpacingWhateverTheTexelsShape(int scale)
    {
        var plane = At(scale);
        var wing = plane.Faces.First(f => f.Own!.Target.Skin == Wing).Own!.Target;
        foreach (var (along, metres) in new[] { (new Vector2(64f, 0f), 4f), (new Vector2(0f, 16f), 2f) })
        {
            var from = (new Vector2(2.5f, 2.5f) * scale) + new Vector2(0.01f, 0.01f);
            var detail = new PaintDetail(PaintDetailKind.Rivets, 0.12f, 0.5f);
            var mask = PaintProjection.Stroke(plane, wing, from, from + (along * scale * 0.85f), detail)!;
            for (int i = 0; i * 0.5f < metres * 0.85f; i++)
            {
                var head = from + (along * scale * (i * 0.5f / metres));
                var between = head + (along * scale * (0.25f / metres));
                Assert.True(Value(mask, head) == 255 && Amount(mask, head) > 90, $"rivet {i}: {Amount(mask, head)} of {Value(mask, head)}");
                Assert.Equal(0, Amount(mask, between));
            }
        }
    }

    [Fact]
    public void ARivetIsRoundOnThePlaneWithALightHeadAndADarkRim()
    {
        var plane = At(8);
        var wing = plane.Faces.First(f => f.Own!.Target.Skin == Wing).Own!.Target;
        var mask = PaintProjection.Stroke(plane, wing, new Vector2(256f, 64f), new Vector2(256f, 64f), new PaintDetail(PaintDetailKind.Rivets, 0.3f))!;
        double light = 0, dark = 0;
        for (int y = 0; y < 128; y++)
        {
            for (int x = 0; x < 512; x++)
            {
                int amount = Amount(mask, new Vector2(x, y));
                float far = new Vector2((x + 0.5f - 256f) / 128f, (y + 0.5f - 64f) / 64f).Length();
                Assert.True(far < 0.17f || amount == 0, $"paint {far} m from the rivet's middle");
                (light, dark) = Value(mask, new Vector2(x, y)) == 255 ? (light + amount, dark) : (light, dark + amount);
            }
        }

        Assert.True(light > dark && dark > 0, $"{light} {dark}");
    }

    [Fact]
    public void APanelLineIsDarkWithALightEdgeOnOneSide()
    {
        var plane = At(4);
        var document = Document(4);
        var wing = plane.Faces.First(f => f.Own!.Target.Skin == Wing).Own!.Target;
        document.Begin(Shade);
        document.Cover(wing, PaintProjection.Stroke(plane, wing, new Vector2(20f, 32f), new Vector2(236f, 32f), new PaintDetail(PaintDetailKind.Line, 0.06f))!);
        document.End();
        foreach (int x in new[] { 40, 128, 200 })
        {
            int[] across = Enumerable.Range(0, 64).Select(y => Grey(document, wing, x, y)).ToArray();
            Assert.Equal(across.Min(), across[31..33].Min());
            Assert.True(across.Min() < 80 && across.Max() > 150, $"{string.Join(",", across[26..38])}");
            int light = Array.IndexOf(across, across.Max());
            Assert.Equal(128, across[light < 32 ? 36 : 27]);
        }
    }

    [Fact]
    public void WearIsRaggedAndOnePlaceAlwaysWearsTheSame()
    {
        var plane = At(4);
        Vector2 from = On(new Vector3(0.5f, 0f, 0f)), to = On(new Vector3(3f, 0f, 0f));
        IReadOnlyDictionary<PaintTarget, PaintMask> Wear(PaintView view, params float[] stops) => stops.Zip(stops.Skip(1))
            .Select(s => PaintProjection.Stroke(plane, view, view.Project(new Vector3(0.5f + (s.First * 2.5f), 0f, 0f))!.Value, view.Project(new Vector3(0.5f + (s.Second * 2.5f), 0f, 0f))!.Value, new PaintDetail(PaintDetailKind.Wear, 0.5f)))
            .SelectMany(m => m).GroupBy(m => m.Key).ToDictionary(g => g.Key, g => Highest(g.Select(m => m.Value).ToArray()));
        var once = Wear(View, 0f, 1f).Single(m => m.Key.Skin == Wing).Value;
        var again = Wear(View, 0f, 1f).Single(m => m.Key.Skin == Wing).Value;
        var pieces = Wear(Look(new Vector3(2f, 8f, 0.5f), new Vector3(2f, 0f, 0f)), 0f, 0.3f, 0.6f, 1f).Single(m => m.Key.Skin == Wing).Value;
        Assert.Equal(once.Amounts, again.Amounts);

        // Another view and other pieces leave the same pattern, but for what the body hides or floats round.
        int worn = 0, bare = 0;
        for (int y = 26; y < 38; y++)
        {
            for (int x = 40; x < 180; x++)
            {
                int amount = Amount(once, new Vector2(x, y));
                Assert.InRange(amount - Amount(pieces, new Vector2(x, y)), -3, 3);
                (worn, bare) = amount > 120 ? (worn + 1, bare) : amount < 20 ? (worn, bare + 1) : (worn, bare);
            }
        }

        Assert.True(worn > 400 && bare > 20, $"{worn} worn, {bare} bare");
        Assert.Equal(once.Colours, again.Colours);
    }

    /// <summary>Three texels for one leave every third one in the same place. The wing, the most of the plane, sets the grain.</summary>
    [Fact]
    public void ADenserTextureWearsWithTheSamePattern()
    {
        PaintedPlane plain = At(4), dense = At(4, body: 3);
        Assert.Equal(4f / 64 / 4, plain.Grain, 5);
        Assert.Equal(plain.Grain, dense.Grain);
        PaintMask Body(PaintedPlane plane) =>
            PaintProjection.Stroke(plane, View, On(new Vector3(0f, 1.4f, 0.2f)), On(new Vector3(2f, 0f, 0.2f)), new PaintDetail(PaintDetailKind.Wear, 0.6f)).Single(m => m.Key.Skin == PaintProjectionTests.Body).Value;
        PaintMask coarse = Body(plain), fine = Body(dense);
        int worn = 0, bare = 0;
        for (int y = 0; y < 128; y++)
        {
            for (int x = 0; x < 128; x++)
            {
                Vector2 at = new(x, y), same = new((x * 3) + 1, (y * 3) + 1);

                // A texel past the edge takes its colour from inside, which is another place on each.
                if (Amount(coarse, at) is not (> 0 and var amount) || Amount(fine, same) == 0)
                {
                    bare++;
                    continue;
                }

                Assert.InRange(amount - Amount(fine, same), -3, 3);
                Assert.InRange(Value(coarse, at) - Value(fine, same), -3, 3);
                worn++;
            }
        }

        Assert.True(worn > 300 && bare > 300, $"{worn} {bare}");
    }

    /// <summary>On top, on the front and on the side, they are fine across and long the other way.</summary>
    [Fact]
    public void ScratchesLieInEverySurface()
    {
        var wear = new PaintDetail(PaintDetailKind.Wear, 1f);
        const float Grain = 0.005f, Little = 0.006f;
        foreach (var (normal, along, across) in new[]
        {
            (System.Numerics.Vector3.UnitY, System.Numerics.Vector3.UnitZ, System.Numerics.Vector3.UnitX),
            (-System.Numerics.Vector3.UnitZ, System.Numerics.Vector3.UnitY, System.Numerics.Vector3.UnitX),
            (System.Numerics.Vector3.UnitX, System.Numerics.Vector3.UnitZ, System.Numerics.Vector3.UnitY),
        })
        {
            float Value(int i, System.Numerics.Vector3 off) =>
                wear.At((along * (i % 40) * 0.031f) + (across * (i / 40) * 0.047f) + off, default, false, 0.002f, normal, Grain).Value;
            float Change(System.Numerics.Vector3 way) => Enumerable.Range(0, 1600).Average(i => MathF.Abs(Value(i, way * Little) - Value(i, default)));
            Assert.True(Change(across) > 2f * Change(along), $"{normal}: {Change(across)} {Change(along)}");
        }
    }

    /// <summary>A small part with many texels would else show what the rest of the plane cannot.</summary>
    [Fact]
    public void WearHasNoDetailUnderThePlanesGrain()
    {
        var wear = new PaintDetail(PaintDetailKind.Wear, 1f);
        (float Amount, byte Value) At(float x, float grain) =>
            wear.At(new System.Numerics.Vector3(x, 0.013f, 0.02f), new System.Numerics.Vector3(0.28f, 0f, 0f), false, 0.002f, System.Numerics.Vector3.UnitY, grain);
        (float Amount, float Value) Change(float grain)
        {
            var steps = Enumerable.Range(0, 4000).Select(i => (A: At(i * 0.003f, grain), B: At((i + 1) * 0.003f, grain))).ToList();
            return (steps.Average(s => MathF.Abs(s.A.Amount - s.B.Amount)), steps.Average(s => MathF.Abs(s.A.Value - s.B.Value)));
        }

        var (fine, coarse) = (Change(0.003f), Change(0.024f));
        Assert.True(coarse.Amount < fine.Amount * 0.6f && coarse.Value < fine.Value * 0.6f, $"{fine} {coarse}");

        // The Balmoral's grain at 4x is 12 mm, and its wear keeps most of the fine flakes and scratches.
        var middle = Change(0.012f);
        Assert.True(middle.Amount > fine.Amount * 0.6f && middle.Value > fine.Value * 0.6f, $"{fine} {middle}");
    }

    [Fact]
    public void WornMetalIsGreyOnEveryPaintAndLetsTheShadingThrough()
    {
        // Half of the wing is darker, as under a panel of the original's.
        var metal = new List<double>();
        foreach (var paint in new[] { new byte[] { 230, 230, 220 }, new byte[] { 20, 30, 80 }, new byte[] { 190, 20, 20 } })
        {
            var document = Document(4);
            document.Colors = new[] { paint, paint, paint };
            var top = Top(At(4));
            document.Begin(PaintBrush.Zone(0));
            document.Cover(top, All());
            document.End();
            document.Begin(Shade with { R = 40, G = 40, B = 40 });
            document.Cover(top, new PaintMask(new PaintArea(128, 0, 128, 64), Enumerable.Repeat((byte)255, 128 * 64).ToArray()));
            document.End();
            Wear(document, At(4));
            var worn = Put(document, top).Where(t => t.A > 200).ToList();
            var seen = worn.Select(t => document.Pick(top, t.X, t.Y)!.Value.Finished).ToList();
            Assert.True(worn.Count > 400, $"{worn.Count}");
            Assert.All(seen, c => Assert.InRange(Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)), 0, 25));
            metal.Add(seen.Average(c => (c.R + c.G + c.B) / 3.0));
            double Under(bool dark) => worn.Where(t => (t.X >= 128) == dark).Average(t => document.Pick(top, t.X, t.Y)!.Value.Finished.G - (t.G * t.A / 255.0));
            Assert.True(Under(false) > Under(true), $"{Under(false)} {Under(true)}");
        }

        Assert.InRange(metal.Min(), 90, 160);
        Assert.True(metal.Max() - metal.Min() < 20, string.Join(" ", metal));
    }

    /// <summary>The later piece of a stroke may leave no dark edge where the one before it ended.</summary>
    [Fact]
    public void AStrokeInPiecesWearsAsOneDoes()
    {
        var plane = At(4);
        PaintDocument whole = Document(4), pieces = Document(4);
        Wear(whole, plane);
        Wear(pieces, plane, 9);
        var one = Put(whole, Top(plane)).ToDictionary(t => (t.X, t.Y));
        var other = Put(pieces, Top(plane)).ToDictionary(t => (t.X, t.Y));
        int apart = one.Count(t => Math.Abs(t.Value.R - other.GetValueOrDefault(t.Key).R) > 8 && t.Value.A > 30);
        Assert.True(one.Count > 400 && apart < one.Count / 100, $"{apart} of {one.Count}");
    }

    [Fact]
    public void WearHoldsNoTraceOfWhatLiesBelowInTheFile()
    {
        var noise = new byte[32 * 32 * 3];
        new Random(3).NextBytes(noise);
        PaintDocument plain = Document(4), detailed = Document(4, noise);
        foreach (var document in new[] { plain, detailed })
        {
            document.Begin(Free);
            Put(document, PaintProjection.Stroke(At(4), View, On(new Vector3(0f, 1.2f, 0.2f)), On(new Vector3(2.5f, 0f, 0.4f)), new PaintDetail(PaintDetailKind.Wear, 0.4f)));
            document.End();
        }

        Assert.Equal(2, plain.Targets.Count(t => t.Surface != null));
        Assert.Equal(Hash(plain), Hash(detailed));
    }

    [Fact]
    public void WearStaysInASelectionAndTheEraserOfFreePaintTakesItOff()
    {
        var plane = At(4);
        var document = Document(4);
        Wear(document, plane, selection: new PaintMask(new PaintArea(0, 0, 100, 64), Enumerable.Repeat((byte)255, 100 * 64).ToArray()));
        Assert.True(Put(document, Top(plane)).Max(t => t.X) == 99);
        document.Begin(Free with { Erases = true });
        document.Cover(Top(plane), All());
        document.End();
        Assert.Empty(Put(document, Top(plane)));
    }

    [Fact]
    public void LinkedWearShowsOnACopyWithFreePaintOfItsOwn()
    {
        var plane = At(4);
        var document = Document(4);
        var top = Top(plane);
        document.Begin(new PaintBrush(PaintLayer.Paint, 200, 20, 20));
        document.Cover(top, All());
        document.End();
        var mask = PaintProjection.Stroke(plane, new PaintTarget(Wing), new Vector2(40f, 32f), new Vector2(200f, 32f), new PaintDetail(PaintDetailKind.Wear, 0.5f))!;
        document.Begin(Free);
        document.Cover(new PaintTarget(Wing), mask);
        document.End();
        var worn = Put(document, new PaintTarget(Wing)).Where(t => t.A > 200).ToList();
        Assert.True(worn.Count > 400);
        Assert.All(worn, t => Assert.InRange(document.Pick(top, t.X, t.Y)!.Value.Finished.G, 45, 255));
    }

    [Fact]
    public void EachBrushLeavesTheSameTexelsTwiceAndUndoGivesTheExactOnesBack()
    {
        var plane = At(4);
        foreach (var kind in Enum.GetValues<PaintDetailKind>())
        {
            var document = Document(4);
            string before = Hash(document);
            void Stroke()
            {
                var detail = new PaintDetail(kind, 0.2f, 0.15f);
                document.Begin(kind == PaintDetailKind.Wear ? Free : Shade);
                if (kind == PaintDetailKind.Smooth)
                {
                    document.Tone(new PaintTarget(Wing), 100, 30, 8);
                }

                Put(document, PaintProjection.Stroke(plane, View, On(new Vector3(0f, 1f, 0.2f)), On(new Vector3(1f, 0f, 0.1f)), detail));
                Put(document, PaintProjection.Stroke(plane, View, On(new Vector3(1f, 0f, 0.1f)), On(new Vector3(2.5f, 0f, 0.4f)), detail));
                document.End();
            }

            Stroke();
            string once = Hash(document);
            Assert.NotEqual(before, once);
            document.Undo();
            Assert.Equal(before, Hash(document));
            document.Redo();
            Assert.Equal(once, Hash(document));
            document.Undo();
            Stroke();
            Assert.Equal(once, Hash(document));
        }
    }

    [Fact]
    public void ALinkedRivetShowsOnACopyWithShadingOfItsOwn()
    {
        var plane = At(4);
        var document = Document(4);
        var top = plane.Faces.First(f => f.Own!.Target.Skin == Wing).Own!.Target;
        document.Begin(new PaintBrush(PaintLayer.Shading, 90, 90, 90) { Size = 40, Hardness = 1 });
        document.Dab(top, 128, 32);
        document.End();
        var mask = PaintProjection.Stroke(plane, new PaintTarget(Wing), new Vector2(128.5f, 32.5f), new Vector2(128.5f, 32.5f), new PaintDetail(PaintDetailKind.Rivets, 0.3f))!;
        document.Begin(Shade);
        document.Cover(new PaintTarget(Wing), mask);
        document.End();
        Assert.True(Grey(document, top, 128, 32) > 200 && Grey(document, new PaintTarget(Wing), 128, 32) > 200);
        Assert.Contains(Enumerable.Range(0, 64), y => Grey(document, top, 128, y) < 90);
    }

    /// <summary>A job may hold none of the original's texels. A smoothing stroke holds one colour, which is a mean.</summary>
    [Fact]
    public void SmoothingPutsOneMeanOfManyTexelsIntoTheFileAndNoOriginalTexel()
    {
        // Every texel of the body differs from its neighbours, and none is the mean.
        var noise = new byte[32 * 32 * 3];
        for (int i = 0; i < 32 * 32; i++)
        {
            noise.AsSpan(i * 3, 3).Fill((byte)((i * 37 % 100) + (i % 2 == 0 ? 20 : 135)));
        }

        foreach (int scale in new[] { 1, 4 })
        {
            var plane = At(scale);
            var document = Document(scale, noise);
            var hit = plane.Pick(View, On(new Vector3(0f, 1f, 0.2f)))!.Value;
            document.Begin(Shade);

            // A brush of one texel still takes the mean of 8 by 8 of the game's.
            document.Tone(hit.Target!.Value, hit.X, hit.Y, 0.5);
            Put(document, PaintProjection.Stroke(plane, View, On(new Vector3(0f, 1f, 0.2f)), On(new Vector3(0f, 1f, -0.5f)), new PaintDetail(PaintDetailKind.Smooth, 0.6f)));
            document.End();
            string zip = Path.Combine(TestData.TempDir(), "job.zip");
            PaintJobFile.Save(Job(document, scale), zip);
            var stored = PaintJobFile.Load(zip).Planes[PlaneNode].Skins.SelectMany(s => s.Value.Layers.Concat(s.Value.Surfaces.SelectMany(c => c.Value))).ToList();
            var (layer, image) = Assert.Single(stored);
            Assert.Equal(PaintLayer.Shading, layer);
            var put = image.Rgba()!.Chunk(4).Where(t => t[3] != 0).Select(t => (t[0], t[1], t[2])).ToList();
            var (r, _, _) = Assert.Single(put.Distinct());
            Assert.InRange(r, 110, 145);
            Assert.True(put.Count > 60 * scale * scale && !noise.Contains(r), $"{put.Count} texels of {r}");

            // And the detail is gone in the middle of the stroke.
            Assert.Equal(r, Grey(document, hit.Target.Value, hit.X, hit.Y));
        }
    }

    [Fact]
    public void TheGameRebuildsWhatTheEditorShows()
    {
        var plane = At(2);
        var document = Document(2);
        foreach (var kind in new[] { PaintDetailKind.Wear, PaintDetailKind.Line, PaintDetailKind.Rivets })
        {
            document.Begin((kind == PaintDetailKind.Wear ? Free : Shade) with { Strength = 0.7 });
            Put(document, PaintProjection.Stroke(plane, View, On(new Vector3(0f, 1f, 0.2f)), On(new Vector3(2.5f, 0f, 0.4f)), new PaintDetail(kind, 0.2f, 0.3f)));
            document.End();
        }

        string zip = Path.Combine(TestData.TempDir(), "job.zip");
        PaintJobFile.Save(Job(document, 2), zip);
        var job = PaintJobFile.Load(zip);
        foreach (var target in document.Targets.ToList())
        {
            // A skin nobody painted comes back at the game's size.
            if (target.Surface != null)
            {
                var flown = PaintJobSkins.Skin(job, PlaneNode, target.Skin, target.Surface, (_, skin) => Grounds(skin, null))!;
                Assert.Equal(document.Finished(target).Shading, flown.Shading);
                Assert.Equal(document.Finished(target).Overlay, flown.Overlay);
                Assert.True(flown.HasOverlay);
            }
        }
    }

    private static PaintTarget Top(PaintedPlane plane) => plane.Faces.First(f => f.Own!.Target.Skin == Wing).Own!.Target;

    private static PaintMask All() => new(new PaintArea(0, 0, 256, 64), Enumerable.Repeat((byte)255, 256 * 64).ToArray());

    // Along the wing at 4x.
    private static void Wear(PaintDocument document, PaintedPlane plane, int pieces = 1, PaintMask? selection = null)
    {
        Vector2 from = new(20f, 32f), to = new(236f, 32f);
        document.Begin(Free);
        for (int i = 0; i < pieces; i++)
        {
            var mask = PaintProjection.Stroke(plane, Top(plane), from.Lerp(to, i / (float)pieces), from.Lerp(to, (i + 1) / (float)pieces), new PaintDetail(PaintDetailKind.Wear, 0.5f))!;
            document.Cover(Top(plane), mask, selection);
        }

        document.End();
    }

    // The free paint a surface holds.
    private static IEnumerable<(int X, int Y, byte R, byte G, byte A)> Put(PaintDocument document, PaintTarget target)
    {
        var skin = document.ToPlane().Skins[target.Skin];
        var layers = target.Surface == null ? skin.Layers : skin.Surfaces[target.Surface];
        if (!layers.TryGetValue(PaintLayer.Paint, out var image))
        {
            yield break;
        }

        var rgba = image.Rgba()!;
        for (int i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i + 3] != 0)
            {
                yield return (image.X + (i / 4 % image.Width), image.Y + (i / 4 / image.Width), rgba[i], rgba[i + 1], rgba[i + 3]);
            }
        }
    }

    // The body can have more texels than its scale gives it, as a small part's texture does.
    private static PaintedPlane At(int scale, int body = 1)
    {
        var all = Fuselage().ToList();
        int Times(string skin) => scale * (skin == Body ? body : 1);
        return new PaintedPlane(all, t => SkinSurfaces.Divide(all.Where(d => d.Texture == t).Select(d => d.Rest).ToList()), Sizes.ToDictionary(s => s.Key, s => (s.Value.Width * Times(s.Key), s.Value.Height * Times(s.Key))));
    }

    private static PaintBitmap Grounds(string skin, byte[]? body)
    {
        int texels = Sizes[skin].Width * Sizes[skin].Height;
        return new PaintBitmap
        {
            Width = Sizes[skin].Width,
            Height = Sizes[skin].Height,
            Shading = skin == Body && body != null ? body : Enumerable.Repeat((byte)128, texels * 3).ToArray(),
            Slot1 = new byte[texels],
            Slot2 = new byte[texels],
            Slot3 = new byte[texels],
        };
    }

    private static PaintDocument Document(int scale, byte[]? body = null)
    {
        var job = new PaintJob { Name = "Test", Scale = scale };
        job.Planes[PlaneNode] = new PaintJobPlane { Base = "TEST" };
        var document = new PaintDocument(job, PlaneNode, (_, skin) => Grounds(skin, body));
        foreach (var (skin, (width, height)) in Sizes)
        {
            document.AddSkin(skin, width, height);
        }

        return document;
    }

    private static PaintJob Job(PaintDocument document, int scale)
    {
        var job = new PaintJob { Name = "Test", Scale = scale };
        job.Planes[PlaneNode] = document.ToPlane();
        return job;
    }

    private static string Hash(PaintDocument document) => PaintJobFile.HashOf(Job(document, 4), PlaneNode);

    private static void Put(PaintDocument document, IReadOnlyDictionary<PaintTarget, PaintMask> masks)
    {
        foreach (var (target, mask) in masks)
        {
            document.Cover(target, mask);
        }
    }

    private static int Grey(PaintDocument document, PaintTarget target, int x, int y) => document.Pick(target, x, y)!.Value.Shading.R;

    private static int Amount(PaintMask mask, Vector2 at) => mask.Area.Has((int)at.X, (int)at.Y) ? mask.Row((int)at.X, (int)at.Y)[0] : 0;

    private static int Value(PaintMask mask, Vector2 at) =>
        mask.Area.Has((int)at.X, (int)at.Y) ? mask.Colours![((((int)at.Y - mask.Area.Y) * mask.Area.Width) + (int)at.X - mask.Area.X) * 3] : 0;

    private static PaintMask Highest(PaintMask[] masks)
    {
        var area = masks.Aggregate(default(PaintArea), (a, m) => a.With(m.Area));
        var amounts = new byte[area.Width * area.Height];
        for (int i = 0; i < amounts.Length; i++)
        {
            amounts[i] = (byte)masks.Max(m => Amount(m, new Vector2(area.X + (i % area.Width), area.Y + (i / area.Width))));
        }

        return new PaintMask(area, amounts);
    }
}
