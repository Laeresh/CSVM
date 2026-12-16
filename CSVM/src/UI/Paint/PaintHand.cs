using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The painter's hand on the flat view. It runs the picked <see cref="PaintTool"/> from the button's press to its release as
/// one undo step. It also takes the keys for tools, undo, brush size and zoom, and holds the 3D view's
/// <see cref="PaintPlaneHand"/>. A stroke ends where the window loses the focus or closes. While one is under way no key
/// works but Escape, which drops a shape. Text fields keep their keys.
/// </summary>
internal sealed partial class PaintHand : Node
{
    // TUNE: the share of its size a key adds to the brush.
    private const double SizeStep = 0.15;

    private readonly PaintWorkbench _bench;
    private readonly PaintPlaneHand _plane;
    private (PaintTool Tool, PaintSpot Spot)? _stroke;
    private bool _painted;

    public PaintHand(PaintWorkbench bench)
    {
        _bench = bench;
        _plane = new PaintPlaneHand(bench);
        bench.Texture.Pressed += Press;
        bench.Texture.Moved += Move;
        bench.Texture.Released += Finish;
        bench.Texture.Drawing += Draw;
        bench.Tools.UndoPressed += Undo;
        bench.Tools.RedoPressed += Redo;
        bench.Tools.Picked += bench.Texture.Redraw;
        bench.Pen.Changed += bench.Texture.Redraw;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut || what == NotificationWMWindowFocusOut)
        {
            Finish();
            _plane.Finish();
        }
    }

    // The editor writes its recovery copy after this.
    public override void _ExitTree() => Settle();

    public void Step() => _plane.Step();

    /// <summary>Ends the stroke under way on either view and waits until the document holds it.</summary>
    public void Settle()
    {
        Finish();
        _plane.Settle();
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true } key || !_bench.IsVisibleInTree() || GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit)
        {
            return;
        }

        if (_stroke is { } stroke)
        {
            if (key.Keycode == Key.Escape)
            {
                stroke.Tool.Drop();
                _bench.Texture.Redraw();
            }
        }
        else if (_plane.Painting)
        {
            if (key.Keycode == Key.Escape)
            {
                _plane.Drop();
            }
        }
        else if (!(key.IsCommandOrControlPressed() ? Command(key) : Plain(key)))
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    private bool Command(InputEventKey key)
    {
        switch (key.Keycode)
        {
            case Key.Z when !key.ShiftPressed:
                Undo();
                return true;
            case Key.Z or Key.Y:
                Redo();
                return true;
            case Key.Key0 or Key.Kp0:
                _bench.Fit();
                return true;
            default:
                return false;
        }
    }

    private bool Plain(InputEventKey key)
    {
        // By place, the two keys right of P, since a German keyboard types brackets with AltGr.
        if (key.PhysicalKeycode is Key.Bracketleft or Key.Bracketright)
        {
            int size = _bench.Pen.Size, step = Math.Max(1, (int)(size * SizeStep));
            _bench.Pen.Size = key.PhysicalKeycode == Key.Bracketleft ? size - step : size + step;
            return true;
        }

        if (key.Keycode is Key.Plus or Key.Equal or Key.KpAdd or Key.Minus or Key.KpSubtract)
        {
            _bench.Zoom(key.Keycode is Key.Minus or Key.KpSubtract ? -1f : 1f);
            return true;
        }

        if (key.AltPressed || _bench.Tools.Tools.FirstOrDefault(t => t.Key == key.Keycode) is not { } tool)
        {
            return false;
        }

        _bench.Tools.Pick(tool);
        return true;
    }

    private void Press(Vector2 at)
    {
        if (_stroke != null || _bench.Document is not { } document || _bench.Tools.Tool is not { } tool)
        {
            return;
        }

        _plane.Settle();
        if (tool.Paints)
        {
            // The flat view may show a surface's own copy, which would hide paint on the skin below it.
            _bench.OpenShared();
        }

        if (_bench.Texture.Target is not { } target)
        {
            return;
        }

        if (tool.Paints)
        {
            if (!document.CanPaint(target))
            {
                _bench.Messages.Refuse(Lines.Text("paint.full"));
                return;
            }

            if (!PaintViews.Shows(_bench.Texture.Kind, _bench.Pen.Layer))
            {
                _bench.Look(PaintViewKind.Finished);
            }

            document.Begin(_bench.Pen.Brush(tool.Erases));
        }

        var spot = new PaintSpot(document, target, _bench.Pen, () => _bench.Plane.Faces);
        (_stroke, _painted) = ((tool, spot), false);
        Take(tool.Press(spot, at));
    }

    private void Move(Vector2 at)
    {
        if (_stroke is { } stroke)
        {
            Take(stroke.Tool.Move(stroke.Spot, at));
        }
    }

    private void Finish()
    {
        if (_stroke is not { } stroke)
        {
            return;
        }

        Take(stroke.Tool.Release(stroke.Spot));
        _stroke = null;
        if (stroke.Tool.Paints)
        {
            stroke.Spot.Document.End();
        }

        if (_painted)
        {
            _bench.Messages.Clear();
        }
    }

    private void Take(IReadOnlyList<PaintChange> changes)
    {
        if (changes.Count > 0)
        {
            _painted = true;
            _bench.Painting(changes);
        }
    }

    private void Undo() => Turn(d => d.Undo());

    private void Redo() => Turn(d => d.Redo());

    private void Turn(Func<PaintDocument, IReadOnlyList<PaintChange>> step)
    {
        Settle();
        if (_bench.Document is { } document && step(document) is { Count: > 0 } changes)
        {
            _bench.Painting(changes);
        }
    }

    private void Draw()
    {
        if (_bench.Colours is not { } colours || _bench.Tools.Tool is not { } tool)
        {
            return;
        }

        tool.Draw(_bench.Texture, _bench.Pen, _bench.Pen.Wet(colours));
        if (tool.Options(_bench.Pen).HasFlag(PaintOptions.Size))
        {
            _bench.Texture.DrawBrush(_bench.Pen.Size);
        }
    }
}
