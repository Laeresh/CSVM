using System;
using System.Linq;
using CSVM.Mech3.Paint;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>What the mouse holds of a picked item.</summary>
internal enum PaintGrip
{
    /// <summary>All of it, to move it.</summary>
    Body,

    /// <summary>The handle that stands off its top edge.</summary>
    Turn,

    /// <summary>A corner, or a line's end.</summary>
    Corner,
}

/// <summary>
/// The frame around a picked item as one view shows it, in that view's pixels. It knows where the handles are, which one a
/// point meets, and what a drag makes of the item. An item keeps the view it was placed in. Another view shows it as a flat card that
/// stands at the item's place on the plane and faces the item's own view.
/// </summary>
internal sealed class PaintItemFrame
{
    // TUNE: the lengths of the handles at scale 1.
    private const float Arm = 26f;
    private const float Reach = 11f;

    // An item cannot be dragged smaller than this, in pixels or texels.
    private const float Least = 2f;

    private readonly PaintPlacing _item;
    private readonly Func<Vector2, Vector2?> _show;
    private readonly Func<Vector2, Vector2?> _take;
    private readonly float _scale;

    private PaintItemFrame(PaintPlacing item, Func<Vector2, Vector2?> show, Func<Vector2, Vector2?> take, float scale) =>
        (_item, _show, _take, _scale) = (item, show, take, scale);

    /// <summary>The frame on the flat view, or null where that shows another skin.</summary>
    public static PaintItemFrame? On(PaintPlacing item, PaintTextureView view, float scale) =>
        item.View == null && view.Target == item.On ? new PaintItemFrame(item, p => view.Framing.ToView(p), p => view.Framing.ToTexel(p), scale) : null;

    /// <summary>The frame in a view of the plane, or null where the card is seen from its edge or from behind.</summary>
    public static PaintItemFrame? On(PaintPlacing item, PaintView view, PaintedPlane plane, float scale)
    {
        if (item.View is not { } own)
        {
            return null;
        }

        if (own == view)
        {
            return new PaintItemFrame(item, p => p, p => p, scale);
        }

        var facing = own.Ray(own.Size / 2f);
        var card = plane.Pick(own, item.At)?.At ?? plane.Middle;

        if ((card - view.Eye).Normalized().Dot(facing) <= 0.15f)
        {
            return null;
        }

        Vector2? Through(PaintView from, PaintView to, Vector2 at)
        {
            var ray = from.Ray(at);
            float along = ray.Dot(facing), far = (card - from.Eye).Dot(facing);
            return along > 0.15f && far > 0f ? to.Project(from.Eye + (ray * (far / along))) : null;
        }

        return new PaintItemFrame(item, p => Through(own, view, p), p => Through(view, own, p), scale);
    }

    /// <summary>The item after a drag from one of its points to another. A corner past the one across turns it over that
    /// way.</summary>
    /// <param name="locked">Whether a corner keeps the proportions <paramref name="item"/> has.</param>
    public static PaintPlacing Dragged(PaintPlacing item, PaintGrip grip, int corner, Vector2 from, Vector2 to, bool locked = false)
    {
        switch (grip)
        {
            case PaintGrip.Body:
                return item with { At = item.At + to - from };
            case PaintGrip.Turn:
                return (from - item.At).LengthSquared() > 0f && (to - item.At).LengthSquared() > 0f
                    ? item with { Turn = Mathf.Wrap(item.Turn + (from - item.At).AngleTo(to - item.At), -MathF.PI, MathF.PI) } : item;
        }

        if (item.Kind == PaintItemKind.Line)
        {
            var (start, end) = corner == 0 ? (item.Ends.From + to - from, item.Ends.To) : (item.Ends.From, item.Ends.To + to - from);
            return Between(item, start, end);
        }

        // The corner across stays where it is.
        var corners = item.Corners();
        var still = corners[(corner + 2) % 4];
        var size = (corners[corner] + to - from - still).Rotated(-item.Turn);
        var side = new Vector2(corner is 1 or 2 ? 1f : -1f, corner >= 2 ? 1f : -1f);
        size *= side;
        var box = size.Abs().Max(new Vector2(Least, Least));
        if (locked)
        {
            // A shape in a file can be flat.
            var was = item.Size.Abs().Max(new Vector2(1e-3f, 1e-3f));
            box = was * MathF.Max(size.Abs().Dot(was) / was.LengthSquared(), Least / MathF.Min(was.X, was.Y));
        }

        size = new Vector2(MathF.CopySign(box.X, size.X), MathF.CopySign(box.Y, size.Y));
        return item with { Size = item.Kind is PaintItemKind.Image or PaintItemKind.Text ? size : box, At = still + (size * side / 2f).Rotated(item.Turn) };
    }

    /// <summary>A line from one point to another, or a rectangle or an ellipse between two corners.</summary>
    public static PaintPlacing Between(PaintPlacing item, Vector2 from, Vector2 to) => item.Kind == PaintItemKind.Line
        ? item with { At = (from + to) / 2f, Size = new Vector2(from.DistanceTo(to), 0f), Turn = from == to ? 0f : (to - from).Angle() }
        : item with { At = (from + to) / 2f, Size = (to - from).Abs().Max(Vector2.One), Turn = 0f };

    /// <summary>The item's own point under one of the view's, or null off the card.</summary>
    public Vector2? Take(Vector2 at) => _take(at);

    /// <summary>Points of the item as the view shows them, or null where it does not show all.</summary>
    public Vector2[]? Show(Vector2[] points)
    {
        var shown = Array.ConvertAll(points, p => _show(p));
        return Array.Exists(shown, p => p is not { } at || !at.IsFinite()) ? null : Array.ConvertAll(shown, p => p!.Value);
    }

    /// <summary>The places of its corner handles, or of a line's two ends. Null where the view does not show them.</summary>
    public Vector2[]? Corners() => Show(_item.Kind == PaintItemKind.Line ? new[] { _item.Ends.From, _item.Ends.To } : _item.Corners());

    /// <summary>The place of the turn handle and the point of the top edge it stands on. A line has none, since its ends turn
    /// it.</summary>
    public (Vector2 Foot, Vector2 At)? TurnHandle()
    {
        if (_item.Kind == PaintItemKind.Line || Show(new[] { _item.At, _item.Place(new Vector2(0f, -MathF.Abs(_item.Size.Y) / 2f)) }) is not { } line)
        {
            return null;
        }

        var up = line[1] - line[0];
        return (line[1], line[1] + ((up.LengthSquared() > 0f ? up.Normalized() : Vector2.Up) * Arm * _scale));
    }

    /// <summary>What a point of the view holds, with the corner's number, or null outside the item.</summary>
    public (PaintGrip Grip, int Corner)? Hit(Vector2 at)
    {
        if (Corners() is not { } corners)
        {
            return null;
        }

        float reach = Reach * _scale;
        if (TurnHandle() is { } turn && turn.At.DistanceTo(at) <= reach)
        {
            return (PaintGrip.Turn, 0);
        }

        int near = Enumerable.Range(0, corners.Length).MinBy(i => corners[i].DistanceSquaredTo(at));
        if (corners[near].DistanceTo(at) <= reach)
        {
            return (PaintGrip.Corner, near);
        }

        bool inside;
        if (_item.Kind == PaintItemKind.Line)
        {
            var line = corners[1] - corners[0];
            float along = line.LengthSquared() > 0f ? Math.Clamp((at - corners[0]).Dot(line) / line.LengthSquared(), 0f, 1f) : 0f;
            inside = at.DistanceTo(corners[0] + (line * along)) <= reach;
        }
        else
        {
            inside = _take(at) is { } point && (point - _item.At).Rotated(-_item.Turn).Abs() is var off && off.X <= MathF.Abs(_item.Size.X) / 2f && off.Y <= MathF.Abs(_item.Size.Y) / 2f;
        }

        return inside ? (PaintGrip.Body, 0) : null;
    }
}
