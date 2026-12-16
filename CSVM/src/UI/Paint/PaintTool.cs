using System;
using System.Collections.Generic;
using CSVM.Mech3;
using Godot;

namespace CSVM.UI.Paint;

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

/// <summary>Where a tool works while the button is down.</summary>
/// <param name="Plane">Answers the plane's UV islands, or null without a 3D model. It can wait for them.</param>
internal sealed record PaintSpot(PaintDocument Document, PaintTarget Target, PaintPen Pen, Func<PaintedPlane?> Plane);

/// <summary>
/// One tool of the flat view. <see cref="PaintHand"/> calls it from the press to the release, inside one undo
/// step, and shows the changes it answers. Points are texels of the painted grid and may lie outside
/// the skin. A new tool is a class of its own, added through <see cref="PaintToolBar.Add"/>.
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

    /// <summary>Gives up what is not painted yet.</summary>
    public virtual void Drop()
    {
    }

    /// <summary>Draws what a release would paint.</summary>
    public virtual void Draw(PaintTextureView view, PaintPen pen, Color colour)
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
        return spot.Document.Dab(spot.Target, at.X, at.Y);
    }

    public override IReadOnlyList<PaintChange> Move(PaintSpot spot, Vector2 at)
    {
        var from = _last;
        _last = at;
        return spot.Document.Line(spot.Target, from.X, from.Y, at.X, at.Y);
    }
}

/// <summary>A shape drawn from the press to the release, which paints it. Until then it stands under the mouse.</summary>
internal sealed class PaintShapeTool(string name, Key key, PaintShapeTool.Shape shape) : PaintTool(name, key)
{
    private (Vector2 From, Vector2 To)? _drawn;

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
        _drawn = (at, at);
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
            return spot.Document.Line(spot.Target, from.X, from.Y, to.X, to.Y);
        }

        var finished = spot.Document.Finished(spot.Target);
        var skin = new PaintArea(0, 0, finished.Width, finished.Height);
        double? line = spot.Pen.Filled ? null : spot.Pen.Size;
        var mask = shape == Shape.Rectangle
            ? PaintShapes.Rectangle(skin, from.X, from.Y, to.X, to.Y, line)
            : PaintShapes.Ellipse(skin, from.X, from.Y, to.X, to.Y, line);
        return from == to || mask == null ? Nothing : spot.Document.Cover(spot.Target, mask);
    }

    public override void Drop() => _drawn = null;

    public override void Draw(PaintTextureView view, PaintPen pen, Color colour)
    {
        if (_drawn is not { } drawn)
        {
            return;
        }

        var (from, to) = drawn;
        if (shape == Shape.Line)
        {
            view.DrawShape(Capsule(from, to, pen.Size / 2f), colour);
            return;
        }

        var (low, high) = (from.Min(to), from.Max(to));
        if (pen.Filled)
        {
            view.DrawShape(Points(low, high), colour);
            return;
        }

        // An outline is the space between the shape grown and the shape shrunk by half the line.
        Vector2 half = new Vector2(pen.Size, pen.Size) / 2f, middle = (low + high) / 2f;
        view.DrawShape(Points(low - half, high + half), colour, Points((low + half).Min(middle), (high - half).Max(middle)));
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
        return spot.Plane()?.Fill(spot.Document, spot.Target, x, y, spot.Pen.Tolerance) ?? spot.Document.Fill(spot.Target, x, y, spot.Pen.Tolerance);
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
}
