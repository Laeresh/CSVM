using System;
using System.Collections.Generic;
using CSVM.Mech3.Paint;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>Rivets, panel lines, worn metal, or a brush that smooths what is there. Worn metal goes into the free
/// paint and the others into the surface layer, whatever ink is picked. Rivets and lines can run straight from the press to the
/// release, with their way under the mouse until then. Both views paint through the plane, so a size in metres is one
/// everywhere.</summary>
internal sealed class PaintDetailTool(string name, Key key, PaintDetailKind kind) : PaintTool(name, key)
{
    private PaintDetail? _stroke;

    // What the stroke has painted on the flat view. The other view's is the PaintAim's.
    private PaintPast _past = new();
    private Vector2 _last;

    // Where a straight one began, its width in texels, and which view it is on.
    private (Vector2 From, float Width, bool Flat)? _straight;

    // Smoothing has its one value, and paints nothing before.
    private bool _toned;

    public PaintDetailKind Kind => kind;

    public override PaintOptions Options(PaintPen pen) => PaintOptions.Width | PaintOptions.Strength | kind switch
    {
        PaintDetailKind.Rivets => PaintOptions.Spacing | PaintOptions.Straight,
        PaintDetailKind.Line => PaintOptions.Straight,
        _ => PaintOptions.None,
    };

    public override PaintBrush Brush(PaintPen pen) =>
        new(kind == PaintDetailKind.Wear ? PaintLayer.Paint : PaintLayer.Shading, 255, 255, 255) { Strength = pen.Strength / 100.0 };

    public override float? Cursor(PaintPen pen, float texel) => pen.Width / 100f / texel;

    public override IReadOnlyList<PaintChange> Press(PaintSpot spot, Vector2 at)
    {
        if (spot.Plane() is not { } plane)
        {
            _stroke = null;
            return Nothing;
        }

        float texel = plane.On(spot.Target, at)?.TexelMetres ?? plane.Texel;
        Start(spot.Pen, at, texel, flat: true);
        if (!_toned)
        {
            spot.Document.Tone(spot.Target, (int)MathF.Floor(at.X), (int)MathF.Floor(at.Y), spot.Pen.Width / 200f / texel, spot.Selection);
            _toned = true;
        }

        return _straight == null ? Go(spot, at) : Nothing;
    }

    public override IReadOnlyList<PaintChange> Move(PaintSpot spot, Vector2 at)
    {
        if (_straight == null)
        {
            return Go(spot, at);
        }

        _last = at;
        return Nothing;
    }

    public override IReadOnlyList<PaintChange> Release(PaintSpot spot) => Ends() is { } to ? Go(spot, to) : Nothing;

    public override void Press(PaintAim aim, Vector2 at)
    {
        Start(aim.Pen, at, aim.Plane.Texel, flat: false);
        if (_straight == null)
        {
            Go(aim, at);
        }
    }

    public override void Move(PaintAim aim, Vector2 at)
    {
        if (_straight == null)
        {
            Go(aim, at);
        }
        else
        {
            _last = at;
        }
    }

    public override void Release(PaintAim aim)
    {
        if (Ends() is { } to)
        {
            Go(aim, to);
        }
    }

    public override void Drop()
    {
        if (_straight != null)
        {
            (_straight, _stroke) = (null, null);
        }
    }

    public override void Draw(PaintPlaneView view, PaintPen pen, Color colour)
    {
        if (_straight is (var from, var width, false))
        {
            view.DrawLine(from, _last, width);
        }
    }

    public override void Draw(PaintTextureView view, PaintPen pen, Color colour)
    {
        if (_straight is (var from, var width, true))
        {
            view.DrawShape(PaintShapeTool.Capsule(from, _last, width / 2f), Colors.Transparent);
        }
    }

    private void Start(PaintPen pen, Vector2 at, float texel, bool flat)
    {
        _stroke = new PaintDetail(kind, pen.Width / 100f, pen.Spacing / 100f);
        (_last, _toned, _past) = (at, kind != PaintDetailKind.Smooth, new PaintPast());
        _straight = pen.Straight && Options(pen).HasFlag(PaintOptions.Straight) ? (at, pen.Width / 100f / texel, flat) : null;
    }

    // The end of a straight one, with the way set back to its start. A click sets a rivet but draws no line.
    private Vector2? Ends()
    {
        var (straight, to) = (_straight, _last);
        _straight = null;
        if (straight is not { } held || (kind == PaintDetailKind.Line && held.From == to))
        {
            return null;
        }

        _last = held.From;
        return to;
    }

    private IReadOnlyList<PaintChange> Go(PaintSpot spot, Vector2 to)
    {
        var from = _last;
        _last = to;
        return _stroke is { } stroke && spot.Plane() is { } plane && PaintProjection.Stroke(plane, spot.Target, from, to, stroke, _past) is { } mask
            ? spot.Document.Cover(spot.Target, mask, spot.Selection) : Nothing;
    }

    private void Go(PaintAim aim, Vector2 to)
    {
        var (plane, view, linked, from, width) = (aim.Plane, aim.View, aim.Linked, _last, aim.Pen.Width);
        _last = to;
        if (_stroke is not { } stroke)
        {
            return;
        }

        if (!_toned)
        {
            if (plane.Pick(view, to) is not { Target: { } under } hit)
            {
                return;
            }

            _toned = true;
            var target = linked ? under with { Surface = null } : under;
            aim.Do(() =>
            {
                aim.Document.Tone(target, hit.X, hit.Y, width / 200f / hit.TexelMetres, plane.Shown(target));
                return Nothing;
            });
        }

        aim.Stroke(from, to, stroke, alone: kind is PaintDetailKind.Rivets or PaintDetailKind.Line);
    }
}
