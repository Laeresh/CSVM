using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The painter's hand on the flat view. It runs the picked <see cref="PaintTool"/> from the button's press to its release as
/// one undo step. It also takes the keys for tools, undo, brush size, zoom and the picked item. Text fields keep theirs.
/// It holds the 3D view's <see cref="PaintPlaneHand"/>, and the <see cref="PaintItemHand"/>, which has a press on either
/// view first. A stroke ends where the window loses the focus or closes, and until then only Escape works, to drop a
/// shape.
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
        var queue = new PaintQueue(Patience);
        Items = new PaintItemHand(bench, queue);
        _plane = new PaintPlaneHand(bench, queue, Items);
        bench.Texture.Pressed += Press;
        bench.Texture.Moved += Move;
        bench.Texture.Released += () =>
        {
            Finish();
            Items.Release();
        };
        bench.Texture.Drawing += Draw;
        bench.Tools.UndoPressed += Undo;
        bench.Tools.RedoPressed += Redo;
        bench.Tools.Picked += bench.Texture.Redraw;
        bench.Pen.Changed += bench.Texture.Redraw;
    }

    /// <summary>Gets a value indicating whether an undo takes back a point of the outline.</summary>
    public bool Setting => Polygon && _bench.Selection.Setting && Items.Picked == null;

    /// <summary>Gets the hand that places, moves and changes items.</summary>
    public PaintItemHand Items { get; }

    /// <summary>Gets a value indicating whether the mouse holds a stroke or an item, which nothing else may end.</summary>
    public bool Busy => _stroke != null || _plane.Painting || Items.Dragging;

    /// <summary>Gets or sets how long an editor opened from now on waits for a stroke. The longest measured takes 0.4 s. A test
    /// run sets far more, so that a busy PC decides nothing.</summary>
    internal static TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(10);

    private bool Polygon => _bench.Tools.Tool is PaintPolygonTool;

    public override void _EnterTree() => GetWindow().FilesDropped += Import;

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut || what == NotificationWMWindowFocusOut)
        {
            Finish();
            _plane.Finish();
            Items.Release();
        }
    }

    // The editor writes its recovery copy after this.
    public override void _ExitTree()
    {
        GetWindow().FilesDropped -= Import;
        Settle();
    }

    public void Step(double seconds)
    {
        _plane.Step();
        Items.Step(seconds);
    }

    /// <summary>Ends the stroke under way on either view and waits until the document holds it.</summary>
    public void Settle()
    {
        Finish();
        _plane.Settle();
        Items.Settle();
    }

    /// <summary>Takes one step of the document that may change the items too, as an undo does.</summary>
    public void Turn(Func<PaintDocument, IReadOnlyList<PaintChange>> step)
    {
        Settle();
        if (_bench.Document is { } document && document.Items is var before && step(document) is { Count: > 0 } changes)
        {
            _bench.Painting(changes);
            Items.Follow(before);
        }
        else if (_bench.Document is { } still)
        {
            Items.Follow(still.Items);
        }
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
        else if (Items.Dragging)
        {
            if (key.Keycode == Key.Escape)
            {
                Items.Drop();
            }
        }
        else if (PaintGizmo.SideOf(key) is { } side)
        {
            _bench.Plane.Look(side);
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
            case Key.V:
                return Items.Paste();
            default:
                return false;
        }
    }

    private bool Plain(InputEventKey key)
    {
        // By place, the two keys right of P, since a German keyboard types brackets with AltGr.
        if (key.PhysicalKeycode is Key.Bracketleft or Key.Bracketright)
        {
            bool wide = Items.Picked == null && _bench.Tools.Tool is PaintDetailTool;
            int size = wide ? _bench.Pen.Width : _bench.Pen.Size, step = Math.Max(1, (int)(size * SizeStep));
            size += key.PhysicalKeycode == Key.Bracketleft ? -step : step;
            (_bench.Pen.Size, _bench.Pen.Width) = wide ? (_bench.Pen.Size, size) : (size, _bench.Pen.Width);
            return true;
        }

        if (key.Keycode is Key.Plus or Key.Equal or Key.KpAdd or Key.Minus or Key.KpSubtract)
        {
            _bench.Zoom(key.Keycode is Key.Minus or Key.KpSubtract ? -1f : 1f);
            return true;
        }

        if (key.Keycode is Key.Enter or Key.KpEnter)
        {
            return Items.Drop() || (Polygon && _bench.Selection.Close()) || _plane.Fill();
        }

        if (key.Keycode == Key.Escape)
        {
            return Items.Drop() || _bench.Selection.Clear();
        }

        if (key.Keycode == Key.Backspace && Polygon)
        {
            return _bench.Selection.Back();
        }

        if (key.Keycode == Key.Delete && Items.Picked != null)
        {
            Items.Delete();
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
        if (Items.Press(flat: true, _bench.Texture.Framing.ToView(at)))
        {
            return;
        }

        var faces = _bench.Plane.Faces;
        _bench.Follow();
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

            var brush = tool.Brush(_bench.Pen);
            if (!PaintViews.Shows(_bench.Texture.Kind, brush.Layer))
            {
                _bench.Look(PaintViewKind.Finished);
            }

            document.Begin(brush);
        }

        // Drawn shapes take the selection when they are placed. Hidden parts are no matter of the flat view's.
        var clip = tool.Paints && faces != null && _bench.Plane.View is { } view ? _bench.Selection.Clip(view) : null;
        var takes = clip != null ? clip.Cover(faces!, target.Surface == null).GetValueOrDefault(target) ?? new PaintMask(default, Array.Empty<byte>())
            : target.Surface == null ? null : faces?.Shown(target);
        var spot = new PaintSpot(document, target, _bench.Pen, () => _bench.Plane.Whole, Items.Place, takes) { Chosen = clip != null };
        (_stroke, _painted) = ((tool, spot), false);
        Take(tool.Press(spot, at));
    }

    private void Move(Vector2 at)
    {
        if (_stroke is { } stroke)
        {
            Take(stroke.Tool.Move(stroke.Spot, at));
        }
        else if (Items.Dragging)
        {
            Items.Move(_bench.Texture.Framing.ToView(at));
        }
    }

    private void Finish()
    {
        if (_stroke is not { } stroke)
        {
            return;
        }

        _stroke = null;
        Take(stroke.Tool.Release(stroke.Spot));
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

    // Files dropped on the window, where nothing stands over the workbench.
    private void Import(string[] files)
    {
        if (_bench.IsVisibleInTree() && !GetWindow().GetEmbeddedSubwindows().Any(w => w.Visible && w.Exclusive))
        {
            Settle();
            foreach (string file in files)
            {
                Items.Import(file);
            }
        }
    }

    // While points are set, the last of them is the player's last step. The document has none of it.
    private void Undo()
    {
        if (Setting)
        {
            _bench.Selection.Back();
        }
        else
        {
            Turn(d => d.Undo());
        }
    }

    private void Redo() => Turn(d => d.Redo());

    private void Draw()
    {
        if (_bench.Colours is not { } colours || _bench.Tools.Tool is not { } tool)
        {
            return;
        }

        _bench.Selection.Draw(_bench.Texture);
        tool.Draw(_bench.Texture, _bench.Pen, _bench.Pen.Wet(colours));
        var plane = _bench.Plane.FacesReady ? _bench.Plane.Faces : null;
        float texel = _bench.Texture is { Under: { } at, Target: { } target } ? plane?.On(target, at)?.TexelMetres ?? plane?.Texel ?? 1f : 1f;
        if (tool.Cursor(_bench.Pen, texel) is { } size)
        {
            _bench.Texture.DrawBrush(size);
        }

        Items.Draw(flat: true, _bench.Texture.Layer);
    }
}
