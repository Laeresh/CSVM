using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using CSVM.Mech3.Paint;
using Godot;
using Xunit;
using static CSVM.Tests.PaintProjectionTests;

namespace CSVM.Tests;

/// <summary>What keeps paint off places it would reach: an outline the player closed, and the one part an image lies on. The
/// plane is a body's side with a wing that leaves it half way up and hides what is below.</summary>
[Trait("Tier", "Quick")]
public class PaintClipTests
{
    private static readonly Vector3 Above = new(0f, 1.6f, 0f), Below = new(0f, 0.7f, 0.5f), OnWing = new(0.6f, 1f, 0.5f);

    // It sees the body under the wing.
    private static readonly PaintView Under = Look(new Vector3(6f, -3f, 3f), new Vector3(0f, 0.5f, 0f));

    private readonly PaintedPlane _plane = Plane(Quad(Body, new(0f, 0f, -1f), new(0f, 2f, 0f), new(0f, 0f, 2f))
        .Concat(Quad(Wing, new(0f, 1f, -1f), new(0f, 0f, 2f), new(4f, 0f, 0f))));

    public static TheoryData<string, string> Bad => new()
    {
        { "part", "3" }, { "part", "\"true\"" }, { "clip", "true" }, { "clip", "{}" }, { "clip", "[]" }, { "clip.view", "[1]" }, { "clip.eye", "null" },
        { "clip.pixels", "[0, 5]" }, { "clip.outline", "[1, 2, 3]" }, { "clip.outline", "[1, \"x\"]" }, { "clip.outline", "[1e39, 0]" },
        { "clip.outline", $"[{string.Join(',', Enumerable.Repeat("1", (PaintClip.MostPoints * 2) + 2))}]" },
    };

    [Fact]
    public void AClosedOutlineTakesWhatShowsInsideItAndNothingElse()
    {
        // From high on the body down onto the wing. The wing hides the rest of the body inside it.
        var clip = new PaintClip(View, View.Outline(new Vector3[] { new(0f, 1.8f, -0.6f), new(0f, 1.8f, 0.6f), new(2f, 1f, 0.8f), new(2f, 1f, -0.4f) }));
        var cover = clip.Cover(_plane, false);
        Assert.Equal(new[] { Body, Wing }, cover.Keys.Select(t => t.Skin).Order());
        Assert.Same(cover, clip.Cover(_plane, false));
        Assert.Same(cover, PaintClip.Cut(cover, cover));
        int inside = 0, outside = 0;
        for (float y = 1.5f; y < View.Size.Y; y += 7f)
        {
            for (float x = 1.5f; x < View.Size.X; x += 7f)
            {
                var at = new Vector2(x, y);
                bool has = clip.Has(at);

                // The wing's far edge shows the texture's first texel again.
                if (_plane.Pick(View, at) is not { Target: { } target } hit || hit.At.X > 3.99f || Around(at).Any(p => clip.Has(p) != has))
                    continue;
                (inside, outside) = (inside + (has ? 1 : 0), outside + (has ? 0 : 1));
                Assert.True((has ? 255 : 0) == Amount(cover, target, hit), $"{at} {target} at {hit.At}, {(has ? "inside" : "outside")}");
            }
        }

        Assert.True(inside > 1000 && outside > 1000, $"{inside} {outside}");
        Assert.Equal(0, Amount(cover, Under, Below));

        // A stroke right across it keeps to it.
        var stroke = PaintProjection.Stroke(_plane, View, On(new Vector3(0.1f, 1f, 0f)), On(new Vector3(3.9f, 1f, 0f)), 0.1f, 1.0);
        var cut = PaintClip.Cut(stroke, cover);
        Assert.Equal(255, Amount(cut, View, new Vector3(1f, 1f, 0f)));
        Assert.Equal((255, 0), (Amount(stroke, View, new Vector3(3f, 1f, 0f)), Amount(cut, View, new Vector3(3f, 1f, 0f))));
        Assert.Empty(PaintClip.Cut(stroke, new PaintClip(View, Array.Empty<Vector2>()).Cover(_plane, false)));
    }

    // Beside, below, off a corner, touching and across: a stroke that misses the outline is cut away and harms no other.
    [Theory]
    [InlineData(20, 0, 0)]
    [InlineData(0, 20, 0)]
    [InlineData(20, 20, 0)]
    [InlineData(-20, 3, 0)]
    [InlineData(10, 0, 0)]
    [InlineData(6, 0, 40)]
    public void PaintBesideAnOutlineOnItsTextureIsCutAway(int x, int y, int left)
    {
        static PaintMask Full(int x, int y) => new(new PaintArea(x, y, 10, 10), Enumerable.Repeat((byte)255, 100).ToArray());
        PaintTarget on = new(Wing), other = new(Wing, "another");
        var masks = new Dictionary<PaintTarget, PaintMask> { [on] = Full(40, 40), [other] = Full(40, 40) };
        var cut = PaintClip.Cut(masks, new Dictionary<PaintTarget, PaintMask> { [on] = Full(40 + x, 40 + y), [other] = Full(40, 40) });
        Assert.Equal(left, cut.TryGetValue(on, out var mask) ? mask.Amounts.Count(a => a > 0) : 0);
        Assert.Equal(100, cut[other].Amounts.Count(a => a == 255));
    }

    [Fact]
    public void AnOutlineEndsWhereItPassesBehindTheEye()
    {
        var places = new Vector3[] { new(0f, 1.8f, 0f), new(0f, 1.2f, 0f), new(12f, 8f, 6f) };
        var shown = View.Outline(places);
        Assert.Equal(4, shown.Length);
        Assert.All(shown, p => Assert.True(p.IsFinite()));
        Assert.Equal(On(places[0]), shown[0]);
        Assert.Empty(View.Outline(places[2..]));

        // Through the long lens of a side it has the same places.
        var far = Far(Above);
        Assert.Equal(places[..2].Append(OnWing).Select(p => far.Project(p)!.Value), far.Outline(places[..2].Append(OnWing).ToArray()));
    }

    [Fact]
    public void AnImageOnOnePartIsWholeThereAndLeavesTheRestClean()
    {
        var item = Image() with { OnePart = true };
        var alone = PaintStamp.Draw(item, _plane, default);
        Assert.Equal(new[] { Body }, alone.Keys.Select(t => t.Skin));
        Assert.Equal((255, 255), (Amount(alone, View, Above), Amount(alone, Under, Below)));

        var all = PaintStamp.Draw(item with { OnePart = false }, _plane, default);
        Assert.Equal(new[] { Body, Wing }, all.Keys.Select(t => t.Skin).Order());
        Assert.Equal((255, 255, 0), (Amount(all, View, Above), Amount(all, View, OnWing), Amount(all, Under, Below)));

        // Its middle says which part it is.
        Assert.Equal(new[] { Wing }, PaintStamp.Draw(item with { At = On(OnWing) }, _plane, default).Keys.Select(t => t.Skin));

        // With the middle past the plane, the nearest one inside its box. With none there, nothing.
        var high = item with { At = On(new Vector3(0f, 2f, 0f)) - new Vector2(0f, 60f) };
        Assert.Null(_plane.Pick(View, high.At));
        Assert.Equal(new[] { Body }, PaintStamp.Draw(high, _plane, default).Keys.Select(t => t.Skin));
        Assert.Empty(PaintStamp.Draw(item with { At = new Vector2(-900f, -900f) }, _plane, default));
    }

    [Fact]
    public void ACutStaysOnThePlaneWhileItsItemMoves()
    {
        var clip = new PaintClip(View, View.Outline(new Vector3[] { new(0f, 1.9f, -0.2f), new(0f, 1.9f, 0.4f), new(0f, 1.1f, 0.4f), new(0f, 1.1f, -0.2f) }));
        var item = Image() with { Clip = clip };
        Vector3 inside = new(0f, 1.5f, 0.1f), outside = new(0f, 1.5f, -0.5f);
        foreach (var at in new[] { item.At, item.At + new Vector2(25f, 10f) })
        {
            var found = PaintStamp.Draw(item with { At = at }, _plane, default);
            Assert.Equal((255, 0), (Amount(found, View, inside), Amount(found, View, outside)));
            Assert.Equal(255, Amount(PaintStamp.Draw(item with { At = at, Clip = null }, _plane, default), View, outside));
            Assert.DoesNotContain(Wing, found.Keys.Select(t => t.Skin));
        }

        Assert.Empty(PaintStamp.Draw(item with { At = item.At + new Vector2(5000f, 0f) }, _plane, default));
    }

    [Fact]
    public void ThePartAndTheCutComeBackFromAFile()
    {
        var item = Image() with { OnePart = true, Clip = new PaintClip(Under, new Vector2[] { new(1.5f, 2f), new(30f, -4.25f), new(7f, 90f) }) };
        var back = PaintPlacing.Read(item.Write(Array.Empty<PaintPiece>()))!;
        Assert.True(back.OnePart);
        Assert.Equal(item.Clip!.View, back.Clip!.View);
        Assert.Equal(item.Clip.Outline, back.Clip.Outline);

        // A job from before either has no such fields, and its items lie on everything.
        var old = Image().Write(Array.Empty<PaintPiece>());
        Assert.False(old.Data!.Value.TryGetProperty("part", out _) || old.Data.Value.TryGetProperty("clip", out _));
        Assert.True(PaintPlacing.Read(old) is { OnePart: false, Clip: null });
    }

    [Theory]
    [MemberData(nameof(Bad))]
    public void ABrokenPartOrCutLeavesTheItemAsADrawingAlone(string key, string value)
    {
        var item = (Image() with { OnePart = true, Clip = new PaintClip(View, new Vector2[] { new(1f, 2f), new(3f, 4f), new(5f, 0f) }) }).Write(Array.Empty<PaintPiece>());
        Assert.NotNull(PaintPlacing.Read(item));
        var data = JsonNode.Parse(item.Data!.Value.GetRawText())!;
        string[] way = key.Split('.');
        (way.Length > 1 ? data[way[0]]! : data)[way[^1]] = JsonNode.Parse(value);
        item.Data = JsonSerializer.SerializeToElement(data);
        Assert.Null(PaintPlacing.Read(item));
    }

    // Over the body from its upper edge to under the wing.
    private static PaintPlacing Image() => new(PaintItemKind.Image)
    {
        View = View, At = On(Above), Size = new Vector2(420f, 560f), Image = PaintImage.Picture(1, 1, new byte[] { 9, 8, 7, 255 }),
    };

    // A wing's texel is up to this many pixels wide in the view.
    private static IEnumerable<Vector2> Around(Vector2 at) => Enumerable.Range(0, 8).Select(i => at + (Vector2.Right * 10f).Rotated(i * Mathf.Pi / 4f));

    private static int Amount(IReadOnlyDictionary<PaintTarget, PaintMask> found, PaintTarget target, PaintHit hit) =>
        found.TryGetValue(target, out var mask) && mask.Area.Has(hit.X, hit.Y) ? mask.Row(hit.X, hit.Y)[0] : 0;

    private int Amount(IReadOnlyDictionary<PaintTarget, PaintMask> found, PaintView view, Vector3 at)
    {
        var hit = _plane.Pick(view, view.Project(at)!.Value)!.Value;
        Assert.InRange(hit.At.DistanceTo(at), 0f, 0.01f);
        return Amount(found, hit.Target!.Value, hit);
    }
}
