using System;
using System.Collections.Generic;
using System.Threading;
using CSVM.Mech3.Paint;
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

    /// <summary>A size on the plane, in place of <see cref="Size"/>.</summary>
    Width = 32,
    Spacing = 64,
    Straight = 128,
}

/// <summary>Where a tool works on the flat view while the button is down.</summary>
/// <param name="Plane">Answers the plane's UV islands, or null without a 3D model. It can wait for them.</param>
/// <param name="Place">Takes an item a tool has drawn. It is an undo step of its own, so such a tool paints nothing.</param>
/// <param name="Selection">The texels that take paint, or null for all: a surface's own copy shows nowhere but on it.</param>
internal sealed record PaintSpot(PaintDocument Document, PaintTarget Target, PaintPen Pen, Func<PaintedPlane?> Plane, Action<PaintPlacing> Place, PaintMask? Selection = null)
{
    /// <summary>Gets a value indicating whether the player chose <see cref="Selection"/>, for a fill to fill it.</summary>
    public bool Chosen { get; init; }
}

/// <summary>
/// Where a tool works on the 3D view while the button is down. <paramref name="View"/> stays the same until the release.
/// What the tool does goes through <paramref name="Project"/> and <paramref name="Do"/> and happens in that order.
/// </summary>
/// <param name="Project">Paints what a projection finds, once it has.</param>
/// <param name="Do">Does a step on the document that needs no projection.</param>
/// <param name="Place">Takes an item a tool has drawn, as <see cref="PaintSpot"/>'s does.</param>
internal sealed record PaintAim(
    PaintDocument Document, PaintPen Pen, PaintedPlane Plane, PaintView View, Action<PaintProject> Project, Action<Func<IReadOnlyList<PaintChange>>> Do,
    Action<PaintPlacing> Place)
{
    private readonly PaintPast _past = new();
    private readonly object _gate = new();

    // The points of the last piece until its projection starts.
    private List<Vector2>? _waiting;

    /// <summary>Gets a value indicating whether the tool paints the skin all surfaces share, not the surface it meets.</summary>
    public bool Linked { get; init; }

    /// <summary>Gets what the player selected, or null. <see cref="Project"/> keeps to it by itself.</summary>
    public PaintClip? Clip { get; init; }

    /// <summary>Gets the brush's radius in metres. A texel counts as <see cref="PaintedPlane.Texel"/> on every skin.</summary>
    public float Radius => Pen.Size / 2f * Plane.Texel;

    /// <summary>The width of a line as wide as the brush, in pixels of the view as they lie at one of its points.</summary>
    public float LineAt(Vector2 at) => Radius * 2f * View.PixelsPerMetre(Plane.Pick(View, at)?.At ?? Plane.Middle);

    /// <summary>Paints the brush's way from one point of the view to another, or a <paramref name="detail"/> brush's. Moves
    /// that come while a projection runs go into the next one together, since one a move falls behind the mouse.
    /// ⚠ <paramref name="from"/> is where the last one ended.</summary>
    /// <param name="alone">Gives each move its own projection. ⚠ Rivets and lines need it: they are not strongest at their
    /// middle, so where two meet the nearer one would win, not the stronger.</param>
    public void Stroke(Vector2 from, Vector2 to, PaintDetail? detail = null, bool alone = false)
    {
        List<Vector2> way;
        lock (_gate)
        {
            if (_waiting != null && !alone)
            {
                _waiting.Add(to);
                return;
            }

            _waiting = way = new List<Vector2> { from, to };
        }

        var (plane, view, radius, hardness, linked) = (Plane, View, Radius, Pen.Hardness / 100.0, Linked);
        Project(stop =>
        {
            lock (_gate)
            {
                _waiting = null;
            }

            return detail == null
                ? PaintProjection.Stroke(plane, view, way, radius, hardness, _past, linked, stop)
                : PaintProjection.Stroke(plane, view, way, detail, _past, linked, stop);
        });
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

    /// <summary>What a stroke puts down.</summary>
    public virtual PaintBrush Brush(PaintPen pen) => pen.Brush(Erases);

    /// <summary>The texels across the ring around the mouse, or null without one. A texel spans <paramref name="texel"/>
    /// metres.</summary>
    public virtual float? Cursor(PaintPen pen, float texel) => Options(pen).HasFlag(PaintOptions.Size) ? pen.Size : null;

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

/// <summary>A shape drawn from the press to the release, which places it as an item. Until then it stands under the
/// mouse.</summary>
internal sealed class PaintShapeTool(string name, Key key, PaintItemKind shape) : PaintTool(name, key)
{
    private (Vector2 From, Vector2 To)? _drawn;

    // On the 3D view the width of an outline in its pixels, else null.
    private float? _line;

    public override bool Paints => false;

    public override PaintOptions Options(PaintPen pen) =>
        shape == PaintItemKind.Line ? base.Options(pen) : PaintOptions.Filled | PaintOptions.Strength | (pen.Filled ? PaintOptions.None : PaintOptions.Size);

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
        if (Taken(spot.Pen) is { } item)
        {
            spot.Place(item with { On = spot.Target });
        }

        return Nothing;
    }

    public override void Press(PaintAim aim, Vector2 at) => (_drawn, _line) = ((at, at), aim.LineAt(at));

    public override void Move(PaintAim aim, Vector2 at) => _drawn = _drawn is { } drawn ? (drawn.From, at) : null;

    public override void Release(PaintAim aim)
    {
        if (Taken(aim.Pen) is { } item)
        {
            aim.Place(item with { View = aim.View, Linked = aim.Linked });
        }
    }

    public override void Drop() => _drawn = null;

    public override void Draw(PaintPlaneView view, PaintPen pen, Color colour)
    {
        if (_drawn is not { } drawn || _line is not { } line)
        {
            return;
        }

        if (shape == PaintItemKind.Line)
        {
            view.DrawLine(drawn.From, drawn.To, pen.Size);
            return;
        }

        var (points, hole) = PaintItemFrame.Between(pen.Placing(shape), drawn.From, drawn.To).Edge(line);
        view.DrawShape(points, colour, hole);
    }

    public override void Draw(PaintTextureView view, PaintPen pen, Color colour)
    {
        if (_drawn is not { } drawn || _line != null)
        {
            return;
        }

        if (shape == PaintItemKind.Line)
        {
            view.DrawShape(Capsule(drawn.From, drawn.To, pen.Size / 2f), colour);
            return;
        }

        var (points, hole) = PaintItemFrame.Between(pen.Placing(shape), drawn.From, drawn.To).Edge(pen.Size);
        view.DrawShape(points, colour, hole);
    }

    /// <summary>The way of a round brush from one point to another.</summary>
    internal static Vector2[] Capsule(Vector2 from, Vector2 to, float radius)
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

    // The drawn shape as an item, or null for a press that went nowhere.
    private PaintPlacing? Taken(PaintPen pen)
    {
        var drawn = _drawn;
        _drawn = null;
        return drawn is var (from, to) && from != to ? PaintItemFrame.Between(pen.Placing(shape), from, to) : null;
    }
}

/// <summary>Fills an area of one colour, on one UV island and its margin. In a selection it fills all of that, on the flat view as
/// far as it shows there.</summary>
internal sealed class PaintFillTool(string name, Key key) : PaintTool(name, key)
{
    public override PaintOptions Options(PaintPen pen) => PaintOptions.Strength | PaintOptions.Tolerance;

    public override IReadOnlyList<PaintChange> Press(PaintSpot spot, Vector2 at)
    {
        var (x, y) = ((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y));
        if (spot is { Chosen: true, Selection: { } chosen })
        {
            return chosen.Area.Has(x, y) && chosen.Row(x, y)[0] > 0 ? spot.Document.Cover(spot.Target, chosen) : Nothing;
        }

        return spot.Plane()?.Fill(spot.Document, spot.Target, x, y, spot.Pen.Tolerance, spot.Selection)
            ?? spot.Document.Fill(spot.Target, x, y, spot.Pen.Tolerance, selection: spot.Selection);
    }

    public override void Press(PaintAim aim, Vector2 at)
    {
        if (aim.Clip is { } clip)
        {
            if (clip.Has(at))
            {
                aim.Project(stop => clip.Cover(aim.Plane, aim.Linked, stop));
            }
        }
        else if (aim.Plane.Pick(aim.View, at) is { Target: { } target } hit)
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
