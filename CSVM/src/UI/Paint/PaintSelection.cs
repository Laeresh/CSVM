using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The outline the player sets with <see cref="PaintPolygonTool"/>. Its points lie on the plane, so they stay where they were
/// clicked when it turns. Once closed it is a selection: every tool paints inside it alone, on all that the view at that moment
/// shows there. Both views hatch that area. Other threads find it, so it can come a few frames late while the plane
/// turns. The paint never waits for the hatching.
/// </summary>
internal sealed class PaintSelection
{
    // TUNE: how near a press has to come to a point, and a point's radius, at scale 1.
    private const float Grab = 10f;
    private const float Dot = 4.5f;

    // TUNE: the view's pixels one cell of the hatching takes, and the cells from stripe to stripe.
    private const int Cell = 3;
    private const int Stripe = 5;

    // TUNE: the seconds the outline rests before the flat view's exact answer is worked out.
    private const double Rest = 0.15;

    // Half of what a clip may have, since an outline partly behind the eye gains some.
    private const int Most = PaintClip.MostPoints / 2;

    private readonly PaintWorkbench _bench;
    private readonly List<Vector3> _points = new();
    private PaintedPlane? _on;
    private PaintClip? _shape;
    private PaintClip? _asked;
    private Task<(byte[] Hatch, Vector2I Size, Vector2 From)>? _finding;
    private (ImageTexture Texture, Vector2 From)? _seen;
    private (PaintClip Shape, PaintTarget Target)? _askedFlat;
    private Task<(byte[] Hatch, PaintArea Area)>? _findingFlat;
    private (ImageTexture Texture, PaintArea Area)? _seenFlat;
    private double _rest;

    public PaintSelection(PaintWorkbench bench) => _bench = bench;

    /// <summary>Gets a value indicating whether the outline is closed, so paint stays inside.</summary>
    public bool Closed { get; private set; }

    /// <summary>Gets a value indicating whether the player is setting points.</summary>
    public bool Setting => !Closed && _points.Count > 0;

    /// <summary>Gets the points in the plane's frame.</summary>
    public IReadOnlyList<Vector3> Points => _points;

    public float Scale { get; set; } = 1f;

    /// <summary>Gets a value indicating whether the hatching on the plane stands as the outline and the view do.</summary>
    internal bool Shown => _finding == null && _asked == _shape && _seen != null;

    internal bool ShownFlat => _findingFlat == null && _seenFlat != null;

    /// <summary>What paint from <paramref name="view"/> stays inside of, or null while nothing is selected.</summary>
    public PaintClip? Clip(PaintView view) => Closed ? Shape(view) : null;

    /// <summary>The point that shows at a place of the view, or -1.</summary>
    public int Find(PaintView view, PaintedPlane plane, Vector2 at)
    {
        var near = Enumerable.Range(0, _points.Count).Where(i => view.Project(_points[i]) is { } p && p.DistanceTo(at) <= Grab * Scale && Seen(view, plane, i));
        return near.DefaultIfEmpty(-1).MinBy(i => i < 0 ? 0f : view.Project(_points[i])!.Value.DistanceTo(at));
    }

    /// <summary>Adds a point to an open outline. False where it has all it can.</summary>
    public bool Add(Vector3 at)
    {
        if (Closed || _points.Count == Most)
        {
            return false;
        }

        _points.Add(at);
        Change();
        return true;
    }

    public void Move(int point, Vector3 to)
    {
        _points[point] = to;
        Change();
    }

    /// <summary>Closes an outline of three or more points.</summary>
    public bool Close()
    {
        if (Closed || _points.Count < 3)
        {
            return false;
        }

        Closed = true;
        Change();
        return true;
    }

    /// <summary>Takes back the last thing done to the outline: the closing, else the last point.</summary>
    public bool Back()
    {
        if (_points.Count == 0)
        {
            return false;
        }

        if (!Closed)
        {
            _points.RemoveAt(_points.Count - 1);
        }

        Closed = false;
        Change();
        return true;
    }

    public bool Clear()
    {
        bool had = _points.Count > 0;
        _points.Clear();
        Closed = false;
        Change();
        return had;
    }

    /// <summary>One frame: takes what the other threads found and asks for what changed since. One question runs at a time, so a
    /// turning plane leaves none behind.</summary>
    public void Step(double seconds)
    {
        _rest += seconds;
        var plane = _bench.Plane.FacesReady ? _bench.Plane.Faces : null;
        if (plane != _on)
        {
            // Hidden parts change what the outline holds.
            (_on, _shape) = (plane, null);
        }

        var shape = plane != null && _bench.Plane.View is { } view && _points.Count > 2 ? Shape(view) : null;
        if (_finding is { IsCompleted: true } done)
        {
            _finding = null;
            if (shape != null)
            {
                _seen = done.IsCompletedSuccessfully && done.Result is var (hatch, size, from) && hatch is { Length: > 0 }
                    ? (TextureUpload.Create(size.X, size.Y, Image.Format.La8, hatch), from) : null;
                _bench.Plane.Redraw();
            }
        }

        if (_findingFlat is { IsCompleted: true } found)
        {
            _findingFlat = null;
            _seenFlat = found.IsCompletedSuccessfully && found.Result is var (cells, area) && cells.Length > 0
                ? (TextureUpload.Create(area.Width, area.Height, Image.Format.La8, cells), area) : null;
            _bench.Texture.Redraw();
        }

        if (shape == null)
        {
            (_asked, _seen, _askedFlat, _seenFlat) = (null, null, null, null);
            return;
        }

        if (_finding == null && _asked != shape)
        {
            (_asked, _rest) = (shape, 0);
            _finding = Task.Run(() => Hatch(shape, plane!));
        }

        if (!_bench.ShowsTexture || _bench.Texture.Target is not { } target || _findingFlat != null || _rest < Rest || _askedFlat == (shape, target))
        {
            return;
        }

        _seenFlat = _askedFlat?.Target == target ? _seenFlat : null;
        _askedFlat = (shape, target);
        _findingFlat = Task.Run(() => Hatch(shape.Cover(plane!, target.Surface == null).GetValueOrDefault(target)));
    }

    /// <summary>Draws the outline, its points and the area on the plane.</summary>
    public void Draw(PaintPlaneView on)
    {
        if (_points.Count == 0 || on.View is not { } view || !on.FacesReady || on.Faces is not { } plane)
        {
            return;
        }

        var layer = on.Layer;
        if (_seen is var (texture, from))
        {
            Draw(layer, texture, from);
        }

        var line = Array.ConvertAll(_points.ToArray(), p => view.Project(p));
        for (int i = 0; i < line.Length - (Closed ? 0 : 1); i++)
        {
            if (line[i] is { } a && line[(i + 1) % line.Length] is { } b)
            {
                layer.DrawLine(a, b, new Color(0f, 0f, 0f, 0.8f), 4f * Scale, antialiased: true);
                layer.DrawDashedLine(a, b, Colors.White, 2f * Scale, 7f * Scale, antialiased: true);
            }
        }

        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] is { } at)
            {
                // The first one is larger as long as a click on it closes the outline.
                float radius = (i == 0 && !Closed ? 1.6f : 1f) * Dot * Scale, strength = Seen(view, plane, i) ? 1f : 0.35f;
                layer.DrawCircle(at, radius + (1.5f * Scale), new Color(0f, 0f, 0f, strength), antialiased: true);
                layer.DrawCircle(at, radius, new Color(1f, 1f, 1f, strength), antialiased: true);
            }
        }
    }

    /// <summary>Draws the area on the flat view, as far as that shows it.</summary>
    public void Draw(PaintTextureView on)
    {
        if (_seenFlat is var (texture, area) && _askedFlat?.Target == on.Target)
        {
            on.Layer.DrawTextureRect(texture, new Rect2(on.Framing.ToView(new Vector2(area.X, area.Y)), new Vector2(area.Width, area.Height) * on.Framing.Zoom), false);
        }
    }

    /// <summary>The cells of the view inside an outline where the plane shows paint, as light and dark stripes. Each cell asks for
    /// its middle alone, so it answers in some milliseconds.</summary>
    internal static (byte[] Hatch, Vector2I Size, Vector2 From) Hatch(PaintClip shape, PaintedPlane plane) => shape.Outline.Count < 3 ? default
        : Hatch(shape.View.Size, shape.Outline, at => shape.Has(at) && plane.Pick(shape.View, at)?.Target != null);

    /// <summary>The cells of the view that show one of <see cref="PaintedPlane.Parts"/>, as the same stripes.</summary>
    internal static (byte[] Hatch, Vector2I Size, Vector2 From) Hatch(PaintView view, PaintedPlane plane, int part)
    {
        var corners = plane.CornersOf(part).Select(view.Project).ToList();
        return Hatch(view.Size, corners.Contains(null) ? new[] { Vector2.Zero, view.Size } : corners.Select(c => c!.Value).ToArray(), at => plane.HidePartUnder(view, at) == part);
    }

    /// <summary>Draws what a Hatch found, at its place in the view.</summary>
    internal static void Draw(Control on, Texture2D texture, Vector2 from) => on.DrawTextureRect(texture, new Rect2(from, texture.GetSize() * Cell), false);

    // The cells around some points of the view that have it.
    private static (byte[] Hatch, Vector2I Size, Vector2 From) Hatch(Vector2 view, IReadOnlyList<Vector2> around, Func<Vector2, bool> has)
    {
        // Whole cells of the view, so that the stripes stand still while a point moves.
        var low = (around.Aggregate((a, b) => a.Min(b)).Clamp(Vector2.Zero, view) / Cell).Floor();
        var high = (around.Aggregate((a, b) => a.Max(b)).Clamp(Vector2.Zero, view) / Cell).Ceil();
        var size = (Vector2I)(high - low);
        byte[] hatch = new byte[size.X * size.Y * 2];
        Parallel.For(0, size.Y, y =>
        {
            for (int x = 0; x < size.X; x++)
            {
                int stripe = ((int)low.X + x + (int)low.Y + y) % Stripe;
                var at = (low + new Vector2(x + 0.5f, y + 0.5f)) * Cell;
                if (stripe < 2 && has(at))
                {
                    Paint(hatch, (y * size.X) + x, stripe);
                }
            }
        });
        return (hatch, size, low * Cell);
    }

    private static (byte[] Hatch, PaintArea Area) Hatch(PaintMask? mask)
    {
        if (mask == null)
        {
            return (Array.Empty<byte>(), default);
        }

        // As many stripes whatever the skin's size, since the whole of it fits the view at first.
        var area = mask.Area;
        int wide = Math.Max(1, Math.Max(area.Width, area.Height) / 160);
        byte[] hatch = new byte[area.Width * area.Height * 2];
        for (int at = 0; at < mask.Amounts.Length; at++)
        {
            int stripe = ((at % area.Width) + (at / area.Width)) / wide % Stripe;
            if (stripe < 2 && mask.Amounts[at] > 127)
            {
                Paint(hatch, at, stripe);
            }
        }

        return (hatch, area);
    }

    private static void Paint(byte[] hatch, int cell, int stripe) => (hatch[cell * 2], hatch[(cell * 2) + 1]) = (stripe == 0 ? (byte)255 : (byte)0, 130);

    private PaintClip Shape(PaintView view)
    {
        if (_shape?.View != view)
        {
            _shape = new PaintClip(view, view.Outline(_points));
        }

        return _shape;
    }

    private bool Seen(PaintView view, PaintedPlane plane, int point) => PaintProjection.Seen(plane, view.Eye.Plain(), _points[point].Plain());

    private void Change()
    {
        _shape = null;
        _bench.Plane.Redraw();
        _bench.Texture.Redraw();
    }
}

/// <summary>Sets the points of <see cref="PaintSelection"/> on the plane and drags them. A click on the first one closes the
/// outline. It does nothing on the flat view, which shows no more than one texture of the outline.</summary>
internal sealed class PaintPolygonTool(string name, Key key, PaintSelection selection) : PaintTool(name, key)
{
    // Pixels the mouse has to leave a point by before it takes it along.
    private const float Slack = 3f;

    private (int Point, Vector2 From, Vector3? Was, bool Moved)? _held;

    public override bool Paints => false;

    public override PaintOptions Options(PaintPen pen) => PaintOptions.None;

    public override IReadOnlyList<PaintChange> Press(PaintSpot spot, Vector2 at) => Nothing;

    public override void Press(PaintAim aim, Vector2 at)
    {
        if (selection.Find(aim.View, aim.Plane, at) is >= 0 and var point)
        {
            _held = (point, at, selection.Points[point], false);
        }
        else if (aim.Plane.Pick(aim.View, at) is { } hit && selection.Add(hit.At))
        {
            _held = (selection.Points.Count - 1, at, null, false);
        }
    }

    public override void Move(PaintAim aim, Vector2 at)
    {
        if (_held is { } held && (held.Moved || held.From.DistanceTo(at) > Slack) && aim.Plane.Pick(aim.View, at) is { } hit)
        {
            _held = held with { Moved = true };
            selection.Move(held.Point, hit.At);
        }
    }

    public override void Release(PaintAim aim)
    {
        if (_held is { Point: 0, Was: not null, Moved: false })
        {
            selection.Close();
        }

        _held = null;
    }

    public override void Drop()
    {
        if (_held is not { } held)
        {
            return;
        }

        _held = null;
        if (held.Was is { } was)
        {
            selection.Move(held.Point, was);
        }
        else
        {
            selection.Back();
        }
    }
}
