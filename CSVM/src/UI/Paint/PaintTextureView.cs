using System;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The flat view of one texture in one of its <see cref="PaintViews"/>, with the UV outline and the cursor over it. The
/// wheel zooms about the mouse, and the middle or right button moves the picture. It paints nothing. The left button comes
/// out as <see cref="Pressed"/>, <see cref="Moved"/> and <see cref="Released"/>, and <see cref="Drawing"/> lets a tool draw.
/// </summary>
internal sealed partial class PaintTextureView : PanelContainer
{
    // TUNE: the zoom from which texels show as squares.
    private const float Squares = 3f;

    // TUNE: how dark the texels are that take no paint, of 255.
    private const byte Shadow = 150;

    private static readonly Color Dark = new(0f, 0f, 0f, 0.55f);
    private static readonly Color Light = new(0.7f, 0.95f, 1f, 0.85f);

    private readonly Control _canvas = new() { ClipContents = true, FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.Cross };
    private readonly Control _over = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly PaintFraming _framing = new();
    private readonly PaintViews _views = new();
    private PaintPicture? _picture;
    private Vector2[] _outline = Array.Empty<Vector2>();
    private Vector2? _mouse;
    private bool _outlined = true;
    private (Vector2 At, float Radius)? _mark;

    // Dark over what shows nowhere on the plane, and where it lies in the skin.
    private (ImageTexture Texture, PaintArea Area)? _shade;

    public PaintTextureView()
    {
        AddChild(_canvas);
        _canvas.AddChild(_over.Filled());
        _canvas.GuiInput += Take;
        _canvas.Draw += DrawPicture;
        _over.Draw += () =>
        {
            if (_mark is { } place)
            {
                Ring(_framing.ToView(place.At), place.Radius * _framing.Zoom);
            }

            Drawing?.Invoke();
        };
        _canvas.Resized += () =>
        {
            _framing.Resize(_canvas.Size);
            Redraw();
        };
        _canvas.MouseExited += () =>
        {
            _mouse = null;
            _over.QueueRedraw();
        };
    }

    /// <summary>Raised with the texel under the mouse when the left button goes down. It may lie outside the skin.</summary>
    public event Action<Vector2>? Pressed;

    /// <summary>Raised with the texel under the mouse as it moves with the button down.</summary>
    public event Action<Vector2>? Moved;

    /// <summary>Raised when the button is up, also where it went up unseen.</summary>
    public event Action? Released;

    /// <summary>Raised while the layer over the picture draws, for <see cref="DrawShape"/> and <see cref="DrawBrush"/>.</summary>
    public event Action? Drawing;

    /// <summary>Gets the texture shown, its rows top-down, or null before the first.</summary>
    public ImageTexture? Picture => _picture?.Texture;

    /// <summary>Gets the skin shown, or null before the first.</summary>
    public PaintTarget? Target { get; private set; }

    /// <summary>Gets or sets the view the next <see cref="Show"/> takes.</summary>
    public PaintViewKind Kind { get; set; }

    /// <summary>Gets or sets the UV outline, pairs of points in texels.</summary>
    public Vector2[] Outline
    {
        get => _outline;
        set
        {
            _outline = value;
            _canvas.QueueRedraw();
        }
    }

    public bool ShowsOutline
    {
        get => _outlined;
        set
        {
            _outlined = value;
            _canvas.QueueRedraw();
        }
    }

    /// <summary>Gets the texel under the mouse, or null while it is elsewhere. It may lie outside the skin.</summary>
    public Vector2? Under => _mouse is { } at && IsVisibleInTree() ? _framing.ToTexel(at) : null;

    internal (Vector2 At, float Radius)? Marked => _mark;

    internal Control Canvas => _canvas;

    /// <summary>Gets what <see cref="Drawing"/> draws on, in the view's pixels.</summary>
    internal Control Layer => _over;

    internal PaintPicture? Shown => _picture;

    internal PaintFraming Framing => _framing;

    /// <summary>Shows <paramref name="skin"/> in the three paint colours. The zoom stays while the target does.</summary>
    public void Show(PaintTarget target, PaintBitmap skin, byte[][] colours)
    {
        var size = new Vector2(skin.Width, skin.Height);
        if (Target?.Skin != target.Skin || _picture?.Texture.GetSize() != size)
        {
            _framing.Open(size);
        }

        Target = target;
        _picture = new PaintPicture(_views.Of(skin, Kind), colours);
        Redraw();
    }

    /// <summary>Takes the changed texels of one area of the skin shown.</summary>
    public void Refresh(PaintBitmap skin, byte[][] colours, PaintArea area) => _picture?.Update(_views.Of(skin, Kind), colours, area);

    public void Fit()
    {
        _framing.Fit();
        Redraw();
    }

    /// <summary>Zooms about the middle.</summary>
    public void Zoom(float steps) => Zoom(_canvas.Size / 2f, steps);

    public void Redraw()
    {
        _canvas.QueueRedraw();
        _over.QueueRedraw();
    }

    /// <summary>Darkens every texel outside <paramref name="shown"/>. Null darkens none.</summary>
    public void Shade(PaintMask? shown)
    {
        _shade = null;
        if (shown != null)
        {
            var area = shown.Area;
            byte[] dark = new byte[area.Width * area.Height * 2];
            for (int y = 0; y < area.Height; y++)
            {
                var row = shown.Row(area.X, area.Y + y);
                for (int x = 0; x < area.Width; x++)
                {
                    dark[(((y * area.Width) + x) * 2) + 1] = row[x] == 0 ? Shadow : (byte)0;
                }
            }

            _shade = (TextureUpload.Create(area.Width, area.Height, Image.Format.La8, dark), area);
        }

        _canvas.QueueRedraw();
    }

    /// <summary>Rings a place of the skin, where the mouse on the 3D view points. Null rings none.</summary>
    public void Mark((Vector2 At, float Radius)? place)
    {
        if (_mark != place)
        {
            _mark = place;
            _over.QueueRedraw();
        }
    }

    /// <summary>The brush's edge around the mouse, <paramref name="size"/> texels across.</summary>
    public void DrawBrush(float size)
    {
        if (_mouse is { } at)
        {
            Ring(at, size / 2f * _framing.Zoom);
        }
    }

    /// <summary>A closed shape of texel points, filled up to its <paramref name="hole"/> and edged so that it shows on any
    /// ground. The hole has as many points as the shape.</summary>
    public void DrawShape(Vector2[] points, Color colour, Vector2[]? hole = null)
    {
        PaintLook.Shape(_over, Array.ConvertAll(points, _framing.ToView), colour, hole == null ? null : Array.ConvertAll(hole, _framing.ToView));
    }

    private void Ring(Vector2 at, float radius) =>
        PaintLook.Edge(_over, Enumerable.Range(0, 49).Select(i => at + (Vector2.FromAngle(MathF.Tau * i / 48f) * radius)).ToArray());

    private void Zoom(Vector2 at, float steps)
    {
        _framing.ZoomAt(at, MathF.Pow(PaintLook.WheelStep, steps));
        Redraw();
    }

    private void DrawPicture()
    {
        if (_picture == null)
        {
            return;
        }

        _canvas.TextureFilter = _framing.Zoom >= Squares ? TextureFilterEnum.NearestWithMipmaps : TextureFilterEnum.LinearWithMipmaps;
        _canvas.DrawTextureRect(_picture.Texture, new Rect2(_framing.Origin, _picture.Texture.GetSize() * _framing.Zoom), false);
        if (_shade is var (shade, area))
        {
            DrawShade(shade, area, _picture.Texture.GetSize());
        }

        if (_outlined && _outline.Length > 1)
        {
            var lines = Array.ConvertAll(_outline, _framing.ToView);
            _canvas.DrawMultiline(lines, Dark, 3f);
            _canvas.DrawMultiline(lines, Light, 1f);
        }
    }

    private void DrawShade(ImageTexture shade, PaintArea area, Vector2 skin)
    {
        var inner = new Rect2(area.X, area.Y, area.Width, area.Height);
        void Fill(Rect2 texels, Texture2D? with)
        {
            var on = new Rect2(_framing.Origin + (texels.Position * _framing.Zoom), texels.Size * _framing.Zoom);
            if (with != null)
            {
                _canvas.DrawTextureRect(with, on, false);
            }
            else if (texels.Size is { X: > 0f, Y: > 0f })
            {
                _canvas.DrawRect(on, new Color(0f, 0f, 0f, Shadow / 255f));
            }
        }

        Fill(inner, shade);
        Fill(new Rect2(0f, 0f, skin.X, inner.Position.Y), null);
        Fill(new Rect2(0f, inner.End.Y, skin.X, skin.Y - inner.End.Y), null);
        Fill(new Rect2(0f, inner.Position.Y, inner.Position.X, inner.Size.Y), null);
        Fill(new Rect2(inner.End.X, inner.Position.Y, skin.X - inner.End.X, inner.Size.Y), null);
    }

    // The press keeps the mouse with this control until the release, wherever that is.
    private void Take(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _mouse = button.Position;
                if (button.Pressed)
                {
                    // The keys of a focused button would work during the stroke.
                    _canvas.GrabFocus();
                    Pressed?.Invoke(_framing.ToTexel(button.Position));
                }
                else
                {
                    Released?.Invoke();
                }

                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                Zoom(wheel.Position, (wheel.ButtonIndex == MouseButton.WheelUp ? 1f : -1f) * (wheel.Factor > 0f ? wheel.Factor : 1f));
                break;
            case InputEventMouseMotion motion:
                _mouse = motion.Position;
                if ((motion.ButtonMask & (MouseButtonMask.Middle | MouseButtonMask.Right)) != 0)
                {
                    _framing.Pan(motion.Relative);
                    _canvas.QueueRedraw();
                }

                // A release that got lost with the focus ends the stroke here.
                if ((motion.ButtonMask & MouseButtonMask.Left) != 0)
                {
                    Moved?.Invoke(_framing.ToTexel(motion.Position));
                }
                else
                {
                    Released?.Invoke();
                }

                break;
            default:
                return;
        }

        _over.QueueRedraw();
        _canvas.AcceptEvent();
    }
}
