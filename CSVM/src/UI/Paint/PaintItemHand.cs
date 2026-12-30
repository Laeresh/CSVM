using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The painter's hand on placed items, which stay picked once placed, with handles in the view they lie in.
/// The tool bar and the colours then change the item. A press outside the frame, Enter and Escape let it go.
/// While the mouse holds an item, the skins show without it and a flat picture of it follows. The release projects it
/// through the same <see cref="PaintQueue"/> as a stroke, as one undo step. ⚠ Whoever reads the document calls <see cref="Settle"/> first.
/// </summary>
internal sealed class PaintItemHand
{
    // TUNE: the seconds a slider or a typed text rests before the item follows.
    private const double Rest = 0.25;

    // TUNE: the share of the view a new image and a new text fit in, and how much of the plane a moved item covers.
    private const float ImageRoom = 0.4f;
    private const float TextRoom = 0.3f;
    private const float Ghostly = 0.75f;

    private readonly PaintWorkbench _bench;
    private readonly PaintQueue _queue;
    private PaintItem? _picked;
    private PaintPlacing? _placing;
    private PaintPlacing? _wanted;
    private double _rest;
    private bool _taking;
    private bool _busy;
    private bool _flat;
    private float _scale = 1f;
    private (bool Flat, PaintItemFrame Frame, PaintGrip Grip, int Corner, Vector2 From, PaintPlacing Start)? _drag;

    // Where the mouse last had it, and whether that kept its proportions.
    private Vector2 _at;
    private bool _locked;
    private (PaintImage Image, bool Own, ImageTexture Texture)? _ghost;

    public PaintItemHand(PaintWorkbench bench, PaintQueue queue)
    {
        (_bench, _queue) = (bench, queue);
        bench.Pen.Changed += FollowPen;
        bench.Layers.Surface.Switch.Toggled += on =>
        {
            if (!_taking && Placing is { View: not null } item && item.Linked != on)
            {
                Want(item with { Linked = on });
            }
        };
        bench.Items.ImagePicked += Import;
        bench.Items.TextPressed += () =>
        {
            var pen = bench.Pen.Placing(PaintItemKind.Text);
            Write(pen with { Text = Lines.Text("paint.text"), Font = PaintArt.Fonts[0] });
            bench.Items.FocusText();
        };
        bench.Items.Picked += Pick;
        bench.Items.Typed += (text, font) =>
        {
            if (Placing is { Kind: PaintItemKind.Text } item && (item.Text != text || item.Font != font) && PaintArt.Letters(text, font) is { } image)
            {
                Want(Lettered(item with { Text = text, Font = font }, image));
            }
        };
        bench.Items.PartsToggled += all =>
        {
            if (Placing is { } item && item.OnePart == all)
            {
                Want(item with { OnePart = !all });
            }
        };
        bench.Items.Moved += Reorder;
        bench.Items.FlipPressed += Flip;
        bench.Items.DuplicatePressed += Duplicate;
        bench.Items.DeletePressed += Delete;
        bench.Items.FlattenPressed += Flatten;
    }

    /// <summary>Gets the picked item, or null.</summary>
    public PaintItem? Picked => _picked;

    /// <summary>Gets a value indicating whether the mouse holds the picked item.</summary>
    public bool Dragging => _drag != null;

    /// <summary>Gets how the picked item lies, as it is meant to once every change under way has come through.</summary>
    internal PaintPlacing? Placing => _wanted ?? _placing;

    /// <summary>Gets or sets what tells whether Shift is down, which keeps an item's proportions while a corner is dragged.</summary>
    internal Func<bool> Locks { get; set; } = () => Input.IsKeyPressed(Key.Shift);

    public void Fit(float scale) => _scale = scale;

    /// <summary>Starts over with another document.</summary>
    public void Open()
    {
        (_picked, _placing, _wanted, _drag, _busy) = (null, null, null, null, false);
        Show();
    }

    /// <summary>One frame: what the player set on a slider or typed, once that rests, and Shift where the mouse rests.</summary>
    public void Step(double seconds)
    {
        if (_drag is { } drag && _placing != drag.Start && _locked != Locks())
        {
            Move(_at);
        }

        _rest += seconds;
        if (_wanted != null && _drag == null && _rest >= Rest)
        {
            Flush();
        }

        _bench.Items.Show(_bench.Document?.Items ?? Array.Empty<PaintItem>(), _picked, _placing);
    }

    /// <summary>Ends a drag, brings the item to what the player set, and waits until the document has it.</summary>
    public void Settle()
    {
        Release();
        Flush();
        _queue.Finish();
    }

    /// <summary>Takes a press on the flat or the 3D view where it meets the picked item, at a point in the view's pixels.
    /// Else it lets the item go and answers false, and the press is the tool's.</summary>
    public bool Press(bool flat, Vector2 at)
    {
        _flat = flat;
        if (_picked == null && !_busy)
        {
            return false;
        }

        Settle();
        if (_placing is { } item && FrameOn(flat) is { } frame && frame.Hit(at) is var (grip, corner) && frame.Take(at) is { } from)
        {
            _drag = (flat, frame, grip, corner, from, item);
            _bench.Plane.Held = true;
            return true;
        }

        LetGo();
        return false;
    }

    public void Move(Vector2 at)
    {
        if (_drag is not { } drag || drag.Frame.Take(at) is not { } to || !to.IsFinite())
        {
            return;
        }

        if (_placing == drag.Start)
        {
            Show(_bench.Document?.Hide(_picked));
        }

        (_at, _locked) = (at, Locks());
        _placing = PaintItemFrame.Dragged(drag.Start, drag.Grip, drag.Corner, drag.From, to, _locked);
        Redraw();
    }

    /// <summary>Puts the item down where the mouse has it.</summary>
    public void Release()
    {
        if (_drag is not { } drag)
        {
            return;
        }

        _drag = null;
        _bench.Plane.Held = false;
        if (_placing != null && _placing != drag.Start)
        {
            // What lies on one part goes to the one in sight under it. The rest stays past what was hidden when it was placed.
            Render(drag.Grip == PaintGrip.Body && _placing is { OnePart: true, View: not null } ? _placing with { Behind = _bench.Plane.Faces?.HiddenPlaces } : _placing, _picked);
        }
        else
        {
            Show(_bench.Document?.Hide(null));
        }
    }

    /// <summary>Puts a dragged item back, or lets the picked one go. False where there is none.</summary>
    public bool Drop()
    {
        if (_drag is { } drag)
        {
            (_placing, _drag, _bench.Plane.Held) = (drag.Start, null, false);
            Show(_bench.Document?.Hide(null));
            Redraw();
            return true;
        }

        if (_picked == null && !_busy)
        {
            return false;
        }

        LetGo();
        return true;
    }

    public void LetGo()
    {
        Settle();
        (_picked, _placing) = (null, null);
        Show();
    }

    /// <summary>Places a new item and picks it, over all others. A shape that meets no paint makes none. What is selected cuts
    /// it. Without that an image or a text lies on one part of the plane, where the player puts its middle.</summary>
    public void Place(PaintPlacing item)
    {
        LetGo();
        var clip = _bench.Plane.View is { } view ? _bench.Selection.Clip(view) : null;
        item = item with
        {
            Clip = clip,
            OnePart = clip == null && item is { View: not null, Kind: PaintItemKind.Image or PaintItemKind.Text },
            Behind = clip != null || item.View != null ? _bench.Plane.Faces?.HiddenPlaces : null,
        };
        if (item.View == null && !PaintViews.Shows(_bench.Texture.Kind, item.Layer))
        {
            _bench.Look(PaintViewKind.Finished);
        }

        Render(item, null);
    }

    /// <summary>Draws every item on <paramref name="skin"/> again after the skin changed size. A text or a picture then comes out
    /// as sharp as the new grid allows.</summary>
    public void Redraw(string skin)
    {
        Settle();
        if (_bench.Document is not { } document)
        {
            return;
        }

        foreach (var item in document.Items.Where(i => i.Drawn.Exists(d => string.Equals(d.Skin, skin, StringComparison.OrdinalIgnoreCase))).ToList())
        {
            if (PaintPlacing.Read(item) is { } placing)
            {
                Render(placing, item);
            }
        }

        Settle();
        LetGo();
    }

    public void Delete()
    {
        Settle();
        if (_picked is { } item)
        {
            Do(d => d.Place(d.Items.Where(i => i != item).ToArray()));
            LetGo();
        }
    }

    /// <summary>Brings the hand back to the document's items after an undo, a redo or a reset. The picked item stays picked
    /// where it only changed.</summary>
    /// <param name="before">The items before that.</param>
    public void Follow(IReadOnlyList<PaintItem> before)
    {
        if (_picked == null || _bench.Document is not { } document || document.Items.Contains(_picked))
        {
            return;
        }

        int at = before.ToList().IndexOf(_picked);
        Take(at >= 0 && before.Count == document.Items.Count && document.Items[at].Kind == _picked.Kind ? document.Items[at] : null);
    }

    /// <summary>Places the picture of a file on the player's machine, or says why not.</summary>
    public void Import(string path) => Import(() => PaintArt.Import(path));

    /// <summary>Places the clipboard's picture. False where it holds none.</summary>
    public bool Paste()
    {
        if (_bench.Document == null || _bench.Clipboard() is not { } image)
        {
            return false;
        }

        Import(() => PaintArt.Of(image));
        return true;
    }

    /// <summary>Draws the picked item's frame over one of the views, and the item itself while it is on its way.</summary>
    public void Draw(bool flat, Control on)
    {
        if (_placing is not { } item || (_drag is { } drag && drag.Flat != flat) || FrameOn(flat) is not { } frame || frame.Corners() is not { } corners)
        {
            return;
        }

        if (_drag != null || _busy)
        {
            DrawGhost(item, frame, on);
        }

        if (item.Kind != PaintItemKind.Line)
        {
            PaintLook.Edge(on, corners.Append(corners[0]).ToArray());
        }

        float half = 5f * _scale;
        if (frame.TurnHandle() is var (foot, turn))
        {
            PaintLook.Edge(on, new[] { foot, turn });
            on.DrawCircle(turn, half + 1.5f, Colors.Black, antialiased: true);
            on.DrawCircle(turn, half, Colors.White, antialiased: true);
        }

        foreach (var corner in corners)
        {
            var box = new Rect2(corner - new Vector2(half, half), new Vector2(half, half) * 2f);
            on.DrawRect(box.Grow(1.5f), Colors.Black);
            on.DrawRect(box, Colors.White);
        }
    }

    /// <summary>The picked item's frame on one of the views, or null where that does not show it.</summary>
    internal PaintItemFrame? FrameOn(bool flat) => _placing is not { } item ? null
        : flat ? PaintItemFrame.On(item, _bench.Texture, _scale)
        : _bench.Plane is { FacesReady: true, View: { } view, Faces: { } faces } ? PaintItemFrame.On(item, view, faces.For(item), _scale) : null;

    // Other letters in place of a text's. Their height stays, and so does how far the old ones were stretched or mirrored.
    private static PaintPlacing Lettered(PaintPlacing item, PaintImage image) => item.Image is not { } old ? item with { Image = image }
        : item with { Image = image, Size = new Vector2(item.Size.X * ((float)image.Width / image.Height) / ((float)old.Width / old.Height), item.Size.Y) };

    private static PaintPlacing Fitted(PaintPlacing item, PaintImage image, Vector2 room) =>
        item with { Image = image, Size = new Vector2(image.Width, image.Height) * Math.Min(room.X / image.Width, room.Y / image.Height) };

    private void Import(Func<PaintImage> read)
    {
        if (_bench.Document == null)
        {
            return;
        }

        try
        {
            var image = read();
            LetGo();
            _bench.Pen.Ink = PaintInk.Paint;
            if (Middle(_bench.Pen.Placing(PaintItemKind.Image), ImageRoom) is var (item, room))
            {
                Place(Fitted(item, image, room));
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _bench.Messages.Refuse(Lines.Format("paint.not_imported", e.Message));
        }
    }

    private void Write(PaintPlacing text)
    {
        if (PaintArt.Letters(text.Text, text.Font) is { } image && Middle(text, TextRoom) is var (item, room))
        {
            Place(Fitted(item, image, room));
        }
    }

    // The item in the middle of the view the player last painted on, and the room it fits in, in the item's own measure. On the
    // plane a selection is its place and its room.
    private (PaintPlacing Item, Vector2 Room)? Middle(PaintPlacing item, float share)
    {
        _bench.Follow();
        if (_flat && _bench.ShowsTexture && _bench.Texture is { Target: { } target, Picture: { } picture } flat)
        {
            var size = picture.GetSize();
            return (item with { On = target, At = flat.Framing.ToTexel(flat.Canvas.Size / 2f).Clamp(Vector2.Zero, size) }, size.Min(flat.Canvas.Size / flat.Framing.Zoom) * share);
        }

        if (_bench.Plane.View is not { } view)
        {
            return null;
        }

        var (at, room) = (view.Size / 2f, view.Size * share);
        if (_bench.Selection.Clip(view)?.Outline is { Count: > 2 } outline)
        {
            Vector2 low = outline.Aggregate((a, b) => a.Min(b)), high = outline.Aggregate((a, b) => a.Max(b));
            (at, room) = ((low + high) / 2f, (high - low).Max(Vector2.One));
        }

        return (item with { View = view, At = at, Linked = _bench.Layers.Surface.Linked }, room);
    }

    private void Pick(PaintItem item)
    {
        Settle();
        Take(_bench.Document?.Items.Contains(item) == true ? item : null);
    }

    // How an item lies, its skin spelt as the document does. Null for one that names a skin this plane lacks.
    private PaintPlacing? Read(PaintItem? item)
    {
        var placing = item == null ? null : PaintPlacing.Read(item);
        if (placing is not { View: null })
        {
            return placing;
        }

        return _bench.Document?.Targets.FirstOrDefault(t => string.Equals(t.Skin, placing.On.Skin, StringComparison.OrdinalIgnoreCase)) is { Skin: not null } known
            ? placing with { On = placing.On with { Skin = known.Skin } } : null;
    }

    // Picks an item of the document as it stands there.
    private void Take(PaintItem? item)
    {
        (_picked, _placing, _wanted) = (item, Read(item), null);
        if (_placing is { } placing)
        {
            _taking = true;
            _bench.Pen.Take(placing);
            if (placing.View != null)
            {
                _bench.Layers.Surface.Switch.ButtonPressed = placing.Linked;
            }
            else if (_bench.ShowsTexture)
            {
                _bench.Layers.Surface.Switch.ButtonPressed = placing.On.Surface == null;
                _bench.Open(placing.On);
            }

            _taking = false;
        }

        Show();
    }

    private void FollowPen()
    {
        if (!_taking && Placing is { } item && _bench.Pen.On(item) is var now && now != item)
        {
            Want(now);
        }
    }

    private void Want(PaintPlacing item) => (_wanted, _rest) = (item, 0);

    private void Flush()
    {
        if (_wanted is not { } wanted)
        {
            return;
        }

        _wanted = null;
        if (_placing != null && wanted != _placing)
        {
            Render(wanted, _picked);
        }
    }

    // Finds what the item covers on another thread and puts it into the document: in place of was, or over the item under it.
    private void Render(PaintPlacing item, PaintItem? was, PaintItem? under = null)
    {
        _queue.Finish();
        if (_bench.Document is not { } document)
        {
            return;
        }

        (_placing, _busy) = (item, true);
        var plane = _bench.Plane.Faces;
        var skin = default(PaintArea);
        if (item.View == null)
        {
            var finished = document.Finished(item.On);
            skin = new PaintArea(0, 0, finished.Width, finished.Height);
        }

        _queue.Add(stop => PaintStamp.Draw(item, plane, skin, stop), cover =>
        {
            var made = document.Made(item, cover);
            if (made.Drawn.Count == 0 && was == null && item.Image == null)
            {
                return;
            }

            var items = document.Items.ToList();
            int at = was != null ? items.IndexOf(was) : under != null ? items.IndexOf(under) + 1 : items.Count;
            if (was != null && at >= 0)
            {
                items[at] = made;
            }
            else
            {
                items.Insert(Math.Max(at, 0), made);
            }

            if (Add(items))
            {
                _picked = made;
            }
        });

        // Also where the projection failed or was given up.
        _queue.Add(() =>
        {
            _busy = false;
            Show(document.Hide(null));
            if (_wanted == null)
            {
                Take(_picked);
            }
            else
            {
                _placing = Read(_picked);
            }
        });
        Redraw();
    }

    private void Reorder(int by)
    {
        Settle();
        if (_picked is { } item && _bench.Document is { } document)
        {
            var items = document.Items.ToList();
            int at = items.IndexOf(item), to = at + by;
            if (at >= 0 && to >= 0 && to < items.Count)
            {
                (items[at], items[to]) = (items[to], items[at]);
                Do(d => d.Place(items));
            }
        }
    }

    private void Flip(bool down)
    {
        Settle();
        if (_placing is { } item && item.Flipped(down) is var now && now != item)
        {
            Render(now, _picked);
        }
    }

    private void Duplicate()
    {
        Settle();
        if (_picked is not { } item || _bench.Document is not { } document)
        {
            return;
        }

        if (_placing is { } placing)
        {
            // Beside the first, so the player sees two.
            float step = Math.Min(placing.Size.Length() / 4f, 24f);
            Render(placing with { At = placing.At + new Vector2(step, step) }, null, item);
            return;
        }

        var copy = item.With(item.Drawn);
        var items = document.Items.ToList();
        items.Insert(items.IndexOf(item) + 1, copy);
        if (Add(items))
        {
            Take(copy);
        }
    }

    private void Flatten()
    {
        Settle();
        if (_picked is { } item)
        {
            Do(d => d.Flatten(item));
            LetGo();
        }
    }

    private bool Add(IReadOnlyList<PaintItem> items)
    {
        if (_bench.Document?.IsCrowdedBy(items) == true)
        {
            _bench.Messages.Refuse(Lines.Format("paint.items_full", PaintDocument.MostItems));
            return false;
        }

        return Do(d => d.Place(items));
    }

    // False where the document has no room, which the message bar then says.
    private bool Do(Func<PaintDocument, IReadOnlyList<PaintChange>?> step)
    {
        if (_bench.Document is not { } document)
        {
            return false;
        }

        if (step(document) is not { } changes)
        {
            _bench.Messages.Refuse(Lines.Text("paint.full"));
            return false;
        }

        _bench.Messages.Clear();
        _bench.Painting(changes);
        return true;
    }

    private void Show(IReadOnlyList<PaintChange>? changes)
    {
        if (changes is { Count: > 0 })
        {
            _bench.Showing(changes);
        }
    }

    private void Show()
    {
        _bench.Tools.Item = _placing?.Kind switch
        {
            null => null,
            PaintItemKind.Line => PaintOptions.Size | PaintOptions.Hardness | PaintOptions.Strength,
            PaintItemKind.Image or PaintItemKind.Text => PaintOptions.Strength,
            _ => PaintOptions.Filled | PaintOptions.Strength | (_placing.Filled ? PaintOptions.None : PaintOptions.Size),
        };
        Redraw();
    }

    private void Redraw()
    {
        _bench.Plane.Redraw();
        _bench.Texture.Redraw();
    }

    private void DrawGhost(PaintPlacing item, PaintItemFrame frame, Control on)
    {
        if (_bench.Colours is not { } colours)
        {
            return;
        }

        var ink = _bench.Pen.Wet(colours);
        ink.A *= Ghostly;
        if (item.Image is { } image)
        {
            if (frame.Corners() is { } corners && Ghost(image, item.OwnColours) is { } texture)
            {
                var tint = item.OwnColours ? new Color(1f, 1f, 1f, ink.A) : ink;
                on.DrawPrimitive(corners, new[] { tint, tint, tint, tint }, new[] { Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down }, texture);
            }

            return;
        }

        float line = PaintStamp.LineOn(item, _bench.Plane.Faces);
        var (points, hole) = item.Kind == PaintItemKind.Line ? (PaintShapeTool.Capsule(item.Ends.From, item.Ends.To, line / 2f), null) : item.Edge(line);
        if (frame.Show(points) is { } shown)
        {
            PaintLook.Shape(on, shown, ink, hole == null ? null : frame.Show(hole));
        }
    }

    // The item's picture for the screen. One that only gives its shape is white, for the ink to tint.
    private ImageTexture? Ghost(PaintImage image, bool own)
    {
        if (_ghost is { } held && held.Image == image && held.Own == own)
        {
            return held.Texture;
        }

        if (image.Rgba() is not { } rgba)
        {
            return null;
        }

        rgba = (byte[])rgba.Clone();
        for (int i = 0; i < rgba.Length && !own; i += 4)
        {
            rgba.AsSpan(i, 3).Fill(255);
        }

        var texture = TextureUpload.Create(image.Width, image.Height, Image.Format.Rgba8, rgba);
        _ghost = (image, own, texture);
        return texture;
    }
}
