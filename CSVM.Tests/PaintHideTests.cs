using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Paint;
using Godot;
using Xunit;
using static CSVM.Tests.PaintProjectionTests;

namespace CSVM.Tests;

/// <summary>Painting while parts of a synthetic plane are hidden: what the view then shows and what takes paint.</summary>
[Trait("Tier", "Quick")]
public class PaintHideTests
{
    private static readonly Vector3 OnBody = new(0f, 1f, 0.2f);
    private static readonly Vector3 OnWing = new(2.5f, 0f, 0.2f);

    // The body's side, the wing at its foot, a floor under the wing, and a blade at the wing's end too small to hide alone.
    private readonly PaintedPlane _plane = Plane(Fuselage().Concat(Quad(Body, new(0f, -1.5f, -2f), new(0f, 0f, 4f), new(6f, 0f, 0f))).Concat(Quad(string.Empty, new(4.2f, 0f, -0.3f), new(0f, 0f, 0.6f), new(0.5f, 0f, 0f))));

    [Fact]
    public void AHiddenPartIsLookedThroughAndTakesNoPaint()
    {
        Assert.Equal(3, _plane.Parts.Count);
        var bare = _plane.Without(Part(_plane, OnWing));
        Assert.True(bare.HidesSome);
        Assert.Equal(Wing, _plane.Pick(View, On(OnWing))!.Value.Target!.Value.Skin);
        var behind = bare.Pick(View, On(OnWing))!.Value;
        Assert.Equal((Body, -1.5f), (behind.Target!.Value.Skin, MathF.Round(behind.At.Y, 3)));

        var stroke = PaintProjection.Stroke(bare, View, On(OnBody), On(OnWing), 0.15f, 1);
        Assert.All(stroke.Keys, t => Assert.Equal(Body, t.Skin));
        Assert.Equal(255, stroke[behind.Target.Value].Row(behind.X, behind.Y)[0]);
        Assert.False(PaintProjection.Stroke(_plane, View, On(OnBody), On(OnWing), 0.15f, 1).TryGetValue(behind.Target.Value, out var blocked) && blocked.Area.Has(behind.X, behind.Y) && blocked.Row(behind.X, behind.Y)[0] > 0);

        var all = new[] { Vector2.Zero, new Vector2(View.Size.X, 0f), View.Size, new Vector2(0f, View.Size.Y) };
        Assert.DoesNotContain(PaintProjection.Polygon(bare, View, all).Keys, t => t.Skin == Wing);
        Assert.DoesNotContain(PaintProjection.Polygon(bare, View, all, linked: true).Keys, t => t.Skin == Wing);
    }

    [Fact]
    public void ASmallPartGoesWithWhatItStandsOn()
    {
        var blade = new Vector3(4.45f, 0f, 0f);
        Assert.Equal(Part(_plane, OnWing), Part(_plane, blade));
        Assert.Equal(-1.5f, _plane.Without(Part(_plane, blade)).Pick(View, On(blade))!.Value.At.Y, 3);
        Assert.Equal(0f, _plane.Only(Part(_plane, OnWing)).Pick(View, On(blade))!.Value.At.Y, 3);
    }

    [Fact]
    public void SomePartAlwaysShowsAndTheWholeComesBack()
    {
        int wing = Part(_plane, OnWing), body = Part(_plane, OnBody);
        var only = _plane.Only(wing);
        Assert.Null(only.Pick(View, On(OnBody)));
        Assert.Same(only, only.Without(wing));
        Assert.Same(only, _plane.Without(body).Without(_plane.Parts.Single(p => p != wing && p != body)));
        Assert.Same(_plane, only.Hiding(Array.Empty<int>()));
        Assert.Same(_plane, _plane.Hiding(_plane.Parts));
        Assert.Null(_plane.HiddenTriangles());
        Assert.Equal(new[] { true, true, false, false, true, true, false, false }, only.HiddenTriangles());
        Assert.Empty(Plane(Fuselage(), divide: false).Parts);
    }

    /// <summary>The switch for linked places is for paint on all of them, seen or not.</summary>
    [Fact]
    public void LinkedPaintReachesTheSameTexelsOnAHiddenPart()
    {
        var plane = Plane(Wings());
        var right = new Vector3(2.5f, 0f, 1f);
        var view = Look(new Vector3(1f, 12f, 0.1f), new Vector3(1f, 0f, 0f));
        var at = view.Project(right)!.Value;
        var bare = plane.Without(plane.HidePartUnder(view, view.Project(right with { X = -2.5f })!.Value)!.Value);
        Assert.True(bare.HidesSome);
        Assert.Equal(new PaintTarget(Wing), Assert.Single(PaintProjection.Dab(bare, view, at, 0.2f, 1, linked: true)).Key);
        Assert.NotEmpty(bare.Places(Wing, new PaintArea(90, 30, 4, 4), bare.Pick(view, at)));

        var own = bare.Pick(view, at)!.Value.Target!.Value;
        var other = plane.SurfacesOf(Wing).Select(s => new PaintTarget(Wing, s)).Single(t => t != own);
        int Filled(PaintedPlane on, PaintTarget target)
        {
            var document = PaintItemTests.Document();
            document.Begin(new PaintBrush(PaintLayer.Paint, 9, 9, 9));
            return on.Fill(document, target, 100, 30, 0).Count;
        }

        Assert.Equal((1, 0, 1, 1), (Filled(bare, own), Filled(bare, other), Filled(plane, other), Filled(bare, new PaintTarget(Wing))));
    }

    /// <summary>An item keeps to what was hidden when it was placed, so no later hiding or showing takes a piece of it.</summary>
    [Fact]
    public void AnItemIsDrawnAsItWasPlacedWhateverIsHiddenNow()
    {
        var bare = _plane.Without(Part(_plane, OnWing));
        var over = new PaintPlacing(PaintItemKind.Rectangle) { View = View, At = View.Size / 2f, Size = View.Size, Ink = (1, 2, 3) };
        var past = over with { Behind = bare.HiddenPlaces };
        Assert.Contains(Cover(_plane, over).Keys, t => t.Skin == Wing);
        Assert.DoesNotContain(Cover(bare, past).Keys, t => t.Skin == Wing);
        Assert.Equal(Cover(_plane, over), Cover(bare, over));
        Assert.Equal(Cover(bare, past), Cover(_plane, past));
        Assert.Equal(Cover(bare, past), Cover(_plane.Only(Part(_plane, OnWing)), past));

        var written = past.Write(Array.Empty<PaintPiece>());
        Assert.Equal(past.Behind, PaintPlacing.Read(written)!.Behind);
        written.Data = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(written.Data!.Value.GetRawText().Replace("\"behind\":[", "\"behind\":[1,"));
        Assert.Null(PaintPlacing.Read(written));
    }

    private static int Part(PaintedPlane plane, Vector3 at) => plane.HidePartUnder(View, On(at))!.Value;

    // What an item covers, by a digest of each mask.
    private static Dictionary<PaintTarget, string> Cover(PaintedPlane plane, PaintPlacing item) =>
        PaintStamp.Draw(item, plane, default).ToDictionary(m => m.Key, m => $"{m.Value.Area} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(m.Value.Amounts))}");
}
