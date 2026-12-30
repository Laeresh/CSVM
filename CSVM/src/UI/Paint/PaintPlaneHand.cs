using System;
using System.Collections.Generic;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The painter's hand on the 3D view. It runs the picked <see cref="PaintTool"/> from the button's press to its release as one
/// undo step. A press opens the texture under it in the flat view. The stroke shows as <see cref="Step"/> takes what
/// the projections found. Whoever reads the document calls <see cref="Settle"/> first.
/// </summary>
internal sealed class PaintPlaneHand
{
    private readonly PaintWorkbench _bench;
    private readonly PaintQueue _queue;
    private readonly PaintItemHand _items;
    private (PaintTool Tool, PaintAim Aim)? _stroke;
    private bool _painted;
    private bool _full;

    public PaintPlaneHand(PaintWorkbench bench, PaintQueue queue, PaintItemHand items)
    {
        (_bench, _queue, _items) = (bench, queue, items);
        bench.Plane.Pressed += Press;
        bench.Plane.Moved += at =>
        {
            _stroke?.Tool.Move(_stroke.Value.Aim, at);
            _items.Move(at);
        };
        bench.Plane.Released += () =>
        {
            Finish();
            _items.Release();
        };
        bench.Plane.Drawing += Draw;
        bench.Tools.Picked += bench.Plane.Redraw;
        bench.Pen.Changed += bench.Plane.Redraw;
    }

    /// <summary>Gets a value indicating whether the button is down on a stroke.</summary>
    public bool Painting => _stroke != null;

    /// <summary>One frame: what the projections have found since the last.</summary>
    public void Step() => _queue.Take();

    /// <summary>Ends the stroke under way. Its last steps may still come.</summary>
    public void Finish()
    {
        if (_stroke is not { } stroke)
        {
            return;
        }

        _stroke = null;
        _bench.Plane.Held = false;
        stroke.Tool.Release(stroke.Aim);
        if (stroke.Tool.Paints)
        {
            _queue.Add(() => End(stroke.Aim.Document));
        }
    }

    /// <summary>Ends the stroke under way and waits until the document has all of it.</summary>
    public void Settle()
    {
        Finish();
        _queue.Finish();
    }

    /// <summary>Gives up what the stroke has not painted yet.</summary>
    public void Drop()
    {
        _stroke?.Tool.Drop();
        _bench.Plane.Redraw();
    }

    /// <summary>Fills the closed outline with the picked ink as one undo step, whatever the tool. False without one.</summary>
    public bool Fill()
    {
        if (_bench.Document is not { } document || _bench.Plane.View is not { } view || _bench.Selection.Clip(view) is not { } clip || _bench.Plane.Faces is not { } plane)
        {
            return false;
        }

        bool linked = _bench.Layers.Surface.Linked;
        Begin(document, _bench.Pen.Brush(false));
        Project(document, stop => clip.Cover(plane, linked, stop));
        _queue.Add(() => End(document));
        return true;
    }

    private void Press(Vector2 at)
    {
        if (_stroke != null || _bench.Document is not { } document || _bench.Tools.Tool is not { } tool || _bench.Plane.View is not { } view || _bench.Plane.Faces is not { } plane)
        {
            return;
        }

        if (_items.Press(flat: false, at))
        {
            return;
        }

        if (tool is PaintPartTool parts)
        {
            parts.Press(at);
            return;
        }

        if (plane.Pick(view, at)?.Target is { } target)
        {
            _bench.Open(target);
        }

        if (tool.Paints)
        {
            Begin(document, tool.Brush(_bench.Pen));
        }

        var clip = _bench.Selection.Clip(view);
        bool linked = _bench.Layers.Surface.Linked;
        PaintProject Cut(PaintProject work) => clip == null ? work : stop => PaintClip.Cut(work(stop), clip.Cover(plane, linked, stop));
        var aim = new PaintAim(document, _bench.Pen, plane, view, work => Project(document, Cut(work)), step => _queue.Add(() => Show(step())), _items.Place) { Linked = linked, Clip = clip };
        _stroke = (tool, aim);
        _bench.Plane.Held = true;
        tool.Press(aim, at);
    }

    private void Begin(PaintDocument document, PaintBrush brush) => _queue.Add(() =>
    {
        document.Begin(brush);
        (_painted, _full) = (false, false);
    });

    private void Project(PaintDocument document, PaintProject work) => _queue.Add(stop => work(stop), masks =>
    {
        foreach (var (target, mask) in masks)
        {
            _full |= !document.CanPaint(target);
            Show(document.Cover(target, mask));
        }
    });

    private void Show(IReadOnlyList<PaintChange> changes)
    {
        if (changes.Count > 0)
        {
            _painted = true;
            _bench.Painting(changes);
        }
    }

    private void End(PaintDocument document)
    {
        document.End();
        if (_full)
        {
            _bench.Messages.Refuse(Lines.Text("paint.full"));
        }
        else if (_painted)
        {
            _bench.Messages.Clear();
        }
    }

    private void Draw()
    {
        if (_bench.Colours is not { } colours || _bench.Tools.Tool is not { } tool)
        {
            return;
        }

        _bench.Selection.Draw(_bench.Plane);
        tool.Draw(_bench.Plane, _bench.Pen, _bench.Pen.Wet(colours));
        if (_bench.Plane is { FacesReady: true, Faces: { } plane } && tool.Cursor(_bench.Pen, plane.Texel) is { } size)
        {
            _bench.Plane.DrawBrush(size);
        }

        _items.Draw(flat: false, _bench.Plane.Layer);
    }
}
