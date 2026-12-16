using System;
using System.Collections.Generic;
using System.Threading;
using CSVM.Mech3;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>Finds what a shape on the 3D view covers. It runs on another thread, so it reads no <see cref="PaintPen"/> and
/// no document.</summary>
internal delegate IReadOnlyDictionary<PaintTarget, PaintMask> PaintProject(CancellationToken stop);

/// <summary>The values of <see cref="PaintPen"/> a tool uses. The tool bar shows their controls while it is picked.</summary>
[Flags]
internal enum PaintOptions
{
    None = 0,
    Size = 1,
    Hardness = 2,
    Strength = 4,
    Filled = 8,
    Tolerance = 16,
}

/// <summary>Where a tool works on the flat view while the button is down.</summary>
/// <param name="Plane">Answers the plane's UV islands, or null without a 3D model. It can wait for them.</param>
/// <param name="Selection">The texels that take paint, or null for all: a surface's own copy shows nowhere but on it.</param>
internal sealed record PaintSpot(PaintDocument Document, PaintTarget Target, PaintPen Pen, Func<PaintedPlane?> Plane, PaintMask? Selection = null);

/// <summary>
/// Where a tool works on the 3D view while the button is down. <paramref name="View"/> stays the same until the release.
/// What the tool does goes through <paramref name="Project"/> and <paramref name="Do"/> and happens in that order.
/// </summary>
/// <param name="Project">Paints what a projection finds, once it has.</param>
/// <param name="Do">Does a step on the document that needs no projection.</param>
internal sealed record PaintAim(
    PaintDocument Document, PaintPen Pen, PaintedPlane Plane, PaintView View, Action<PaintProject> Project, Action<Func<IReadOnlyList<PaintChange>>> Do)
{
    /// <summary>Gets a value indicating whether the tool paints the skin all surfaces share, not the surface it meets.</summary>
    public bool Linked { get; init; }

    /// <summary>Gets the brush's radius in metres. A texel counts as <see cref="PaintedPlane.Texel"/> on every skin.</summary>
    public float Radius => Pen.Size / 2f * Plane.Texel;

    /// <summary>The width of a line as wide as the brush, in pixels of the view as they lie at one of its points.</summary>
    public float LineAt(Vector2 at) => Radius * 2f * View.PixelsPerMetre(Plane.Pick(View, at)?.At ?? Plane.Middle);

    /// <summary>Paints the brush's way from one point of the view to another.</summary>
    public void Stroke(Vector2 from, Vector2 to)
    {
        var (plane, view, radius, hardness, linked) = (Plane, View, Radius, Pen.Hardness / 100.0, Linked);
        Project(stop => PaintProjection.Stroke(plane, view, from, to, radius, hardness, linked, stop));
    }
}

/// <summary>
/// One tool. <see cref="PaintHand"/> calls it on the flat view, from the press to the release, inside one undo
/// step, and shows the changes it answers. Points are texels of the painted grid there and may lie outside
/// the skin. <see cref="PaintPlaneHand"/> calls it with a <see cref="PaintAim"/> and points of the 3D view. Every
/// tool works there, since the flat view can be hidden. A new tool is a class of its own, added through
/// <see cref="PaintToolBar.Add"/>.
/// </summary>
internal abstract class PaintTool(string name, Key key)
{
    /// <summary>Gets the button's label.</summary>
    public string Name { get; } = name;

    /// <summary>Gets the key that picks it.</summary>
    public Key Key { get; } = key;

    /// <summary>Gets a value indicating whether it changes the document. A tool that does not gets no undo step.</summary>
    public virtual bool Paints => true;

    public virtual bool Erases => false;

    protected static IReadOnlyList<PaintChange> Nothing => Array.Empty<PaintChange>();

    public virtual PaintOptions Options(PaintPen pen) => PaintOptions.Size | PaintOptions.Hardness | PaintOptions.Strength;

    public abstract IReadOnlyList<PaintChange> Press(PaintSpot spot, Vector2 at);

    public virtual IReadOnlyList<PaintChange> Move(PaintSpot spot, Vector2 at) => Nothing;

    public virtual IReadOnlyList<PaintChange> Release(PaintSpot spot) => Nothing;

    public abstract void Press(PaintAim aim, Vector2 at);

    public virtual void Move(PaintAim aim, Vector2 at)
    {
    }

    public virtual void Release(PaintAim aim)
    {
    }

    /// <summary>Gives up what is not painted yet.</summary>
    public virtual void Drop()
    {
    }

    /// <summary>Draws what a release would paint.</summary>
    public virtual void Draw(PaintTextureView view, PaintPen pen, Color colour)
    {
    }

    /// <summary>The same on the 3D view.</summary>
    public virtual void Draw(PaintPlaneView view, PaintPen pen, Color colour)
    {
    }
}

/// <summary>The brush, or the eraser of the layer the brush paints.</summary>
internal sealed class PaintBrushTool(string name, Key key, bool erases) : PaintTool(name, key)
{
    private Vector2 _last;

    public override bool Erases => erases;

    public override IReadOnlyList<PaintChange> Press(PaintSpot spot, Vector2 at)
    {
        _last = at;
        return spot.Document.Dab(spot.Target, at.X, at.Y, spot.Selection);
    }

    public override IReadOnlyList<PaintChange> Move(PaintSpot spot, Vector2 at)
    {
        var from = _last;
        _last = at;
        return spot.Document.Line(spot.Target, from.X, from.Y, at.X, at.Y, spot.Selection);
    }

    public override void Press(PaintAim aim, Vector2 at)
    {
        _last = at;
        aim.Stroke(at, at);
    }

    public override void Move(PaintAim aim, Vector2 at)
    {
        aim.Stroke(_last, at);
        _last = at;
    }
}

/// <summary>A shape drawn from the press to the release, which paints it. Until then it stands under the mouse.</summary>
internal sealed class PaintShapeTool(string name, Key key, PaintShapeTool.Shape shape) : PaintTool(name, key)
{
    private (Vector2 From, Vector2 To)? _drawn;

    // On the 3D view the width of an outline in its pixels, else null.
    private float? _line;

    internal enum Shape
    {
        Line,
        Rectangle,
        Ellipse,
    }

    public override PaintOptions Options(PaintPen pen) =>
        shape == Shape.Line ? base.Options(pen) : PaintOptions.Filled | PaintOptions.Strength | (pen.Filled ? PaintOptions.None : PaintOptions.Size);

    public override IReadOnlyList<PaintChange> Press(PaintSpot spot, Vector2 at)
    {
        (_drawn, _line) = ((at, at), null);
        return Nothing;
    }

    public override IReadOnlyList<PaintChange> Move(PaintSpot spot, Vector2 at)
    {
        _drawn = _drawn is { } drawn ? (drawn.From, at) : null;
        return Nothing;
    }

    public override IReadOnlyList<PaintChange> Release(PaintSpot spot)
    {
        if (_drawn is not { } drawn)
        {
            return Nothing;
        }

        var (from, to) = drawn;
        _drawn = null;
        if (shape == Shape.Line)
        {
            return spot.Document.Line(spot.Target, from.X, from.Y, to.X, to.Y, spot.Selection);
        }

        var finished = spot.Document.Finished(spot.Target);
        var skin = new PaintArea(0, 0, finished.Width, finished.Height);
        double? line = spot.Pen.Filled ? null : spot.Pen.Size;
        var mask = shape == Shape.Rectangle
            ? PaintShapes.Rectangle(skin, from.X, from.Y, to.X, to.Y, line)
            : PaintShapes.Ellipse(skin, from.X, from.Y, to.X, to.Y, line);
        return from == to || mask == null ? Nothing : spot.Document.Cover(spot.Target, mask, spot.Selection);
    }

    public override void Press(PaintAim aim, Vector2 at) => (_drawn, _line) = ((at, at), aim.LineAt(at));

    public override void Move(PaintAim aim, Vector2 at) => _drawn = _drawn is { } drawn ? (drawn.From, at) : null;

    public override void Release(PaintAim aim)
    {
        if (_drawn is not { } drawn)
        {
            return;
        }

        _drawn = null;
        if (shape == Shape.Line)
        {
            aim.Stroke(drawn.From, drawn.To);
        }
        else if (drawn.From != drawn.To)
        {
            // As the view shows it, so it lies on the plane as the preview stood over it.
            var (plane, view, linked) = (aim.Plane, aim.View, aim.Linked);
            var (points, hole) = Between(drawn.From, drawn.To, aim.Pen.Filled ? null : _line);
            aim.Project(stop => PaintProjection.Polygon(plane, view, points, linked, hole, stop));
        }
    }

    public override void Drop() => _drawn = null;

    public override void Draw(PaintPlaneView view, PaintPen pen, Color colour)
    {
        if (_drawn is not { } drawn || _line is not { } line)
        {
            return;
        }

        if (shape == Shape.Line)
        {
            view.DrawLine(drawn.From, drawn.To, pen.Size);
            return;
        }

        var (points, hole) = Between(drawn.From, drawn.To, pen.Filled ? null : line);
        view.DrawShape(points, colour, hole);
    }

    public override void Draw(PaintTextureView view, PaintPen pen, Color colour)
    {
        if (_drawn is not { } drawn || _line != null)
        {
            return;
        }

        var (from, to) = drawn;
        if (shape == Shape.Line)
        {
            view.DrawShape(Capsule(from, to, pen.Size / 2f), colour);
            return;
        }

        var (points, hole) = Between(from, to, pen.Filled ? null : pen.Size);
        view.DrawShape(points, colour, hole);
    }

    private static Vector2[] Capsule(Vector2 from, Vector2 to, float radius)
    {
        const int Half = 24;
        float turn = from == to ? 0f : (to - from).Angle();
        var points = new Vector2[(Half + 1) * 2];
        for (int i = 0; i <= Half; i++)
        {
            float angle = turn - (MathF.PI / 2f) + (MathF.PI * i / Half);
            points[i] = to + (Vector2.FromAngle(angle) * radius);
            points[Half + 1 + i] = from + (Vector2.FromAngle(angle + MathF.PI) * radius);
        }

        return points;
    }

    // The shape between two corners. An outline is the space between the shape grown and the shape shrunk by half the line.
    private (Vector2[] Points, Vector2[]? Hole) Between(Vector2 from, Vector2 to, float? line)
    {
        var (low, high) = (from.Min(to), from.Max(to));
        if (line is not { } width)
        {
            return (Points(low, high), null);
        }

        Vector2 half = new Vector2(width, width) / 2f, inner = low + half, outer = high - half;
        return (Points(low - half, high + half), inner.X < outer.X && inner.Y < outer.Y ? Points(inner, outer) : null);
    }

    private Vector2[] Points(Vector2 low, Vector2 high)
    {
        if (shape == Shape.Rectangle)
        {
            return new[] { low, new Vector2(high.X, low.Y), high, new Vector2(low.X, high.Y) };
        }

        const int Round = 64;
        var points = new Vector2[Round];
        for (int i = 0; i < Round; i++)
        {
            points[i] = ((low + high) / 2f) + (Vector2.FromAngle(MathF.Tau * i / Round) * (high - low) / 2f);
        }

        return points;
    }
}

/// <summary>Fills an area of one colour, on one UV island and its margin.</summary>
internal sealed class PaintFillTool(string name, Key key) : PaintTool(name, key)
{
    public override PaintOptions Options(PaintPen pen) => PaintOptions.Strength | PaintOptions.Tolerance;

    public override IReadOnlyList<PaintChange> Press(PaintSpot spot, Vector2 at)
    {
        var (x, y) = ((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y));
        return spot.Plane()?.Fill(spot.Document, spot.Target, x, y, spot.Pen.Tolerance, spot.Selection)
            ?? spot.Document.Fill(spot.Target, x, y, spot.Pen.Tolerance, selection: spot.Selection);
    }

    public override void Press(PaintAim aim, Vector2 at)
    {
        if (aim.Plane.Pick(aim.View, at) is { Target: { } target } hit)
        {
            int tolerance = aim.Pen.Tolerance;
            target = aim.Linked ? target with { Surface = null } : target;
            aim.Do(() => aim.Plane.Fill(aim.Document, target, hit.X, hit.Y, tolerance));
        }
    }
}

/// <summary>Takes the zone or the colour under the mouse for the brush.</summary>
internal sealed class PaintPickTool(string name, Key key) : PaintTool(name, key)
{
    public override bool Paints => false;

    public override PaintOptions Options(PaintPen pen) => PaintOptions.None;

    public override IReadOnlyList<PaintChange> Press(PaintSpot spot, Vector2 at)
    {
        if (spot.Document.Pick(spot.Target, (int)MathF.Floor(at.X), (int)MathF.Floor(at.Y)) is { } pick)
        {
            spot.Pen.Take(pick);
        }

        return Nothing;
    }

    public override IReadOnlyList<PaintChange> Move(PaintSpot spot, Vector2 at) => Press(spot, at);

    public override void Press(PaintAim aim, Vector2 at)
    {
        if (aim.Plane.Pick(aim.View, at) is { Target: { } target } hit)
        {
            aim.Do(() =>
            {
                if (aim.Document.Pick(target, hit.X, hit.Y) is { } pick)
                {
                    aim.Pen.Take(pick);
                }

                return Nothing;
            });
        }
    }

    public override void Move(PaintAim aim, Vector2 at) => Press(aim, at);
}
