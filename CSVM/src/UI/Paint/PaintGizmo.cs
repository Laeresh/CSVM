using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.UI.Hangar;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The plane's six sides in a corner of the 3D view, each a label that turns with the camera. A click on one raises
/// <see cref="Picked"/>. The side the camera already looks at has no label, so the one behind it takes that place.
/// Where two would lie over each other the farther one steps aside, so all can be clicked from anywhere.
/// It keeps every press on it from the view below.
/// </summary>
internal sealed partial class PaintGizmo : Control
{
    // TUNE: all at scale 1. The radius, how far the labels stand from the middle, the share of the editor's type size, and
    // the space around the words.
    private const float Radius = 72f;
    private const float Arm = 48f;
    private const float Type = 0.8f;
    private static readonly Vector2 Around = new(5f, 2f);

    // The keys Blender has for them.
    private static readonly (HangarPreviewSide Side, string Line, Key Key, bool Ctrl)[] Sides =
    {
        (HangarPreviewSide.Front, "paint.side_front", Key.Kp1, false),
        (HangarPreviewSide.Back, "paint.side_back", Key.Kp1, true),
        (HangarPreviewSide.Right, "paint.side_right", Key.Kp3, false),
        (HangarPreviewSide.Left, "paint.side_left", Key.Kp3, true),
        (HangarPreviewSide.Top, "paint.side_top", Key.Kp7, false),
        (HangarPreviewSide.Bottom, "paint.side_bottom", Key.Kp7, true),
    };

    private readonly HangarPreviewCamera _camera;
    private float _scale;
    private Vector2? _mouse;
    private HangarPreviewSide? _pressed;

    public PaintGizmo(HangarPreviewCamera camera)
    {
        _camera = camera;
        (SizeFlagsHorizontal, SizeFlagsVertical) = (SizeFlags.ShrinkEnd, SizeFlags.ShrinkBegin);
        Fit(1f);
        GuiInput += Take;
        MouseExited += () =>
        {
            _mouse = null;
            QueueRedraw();
        };
    }

    public event Action<HangarPreviewSide>? Picked;

    private Vector2 Middle => CustomMinimumSize / 2f;

    private int TypeSize => Mathf.RoundToInt(PaintLook.TypeSize * Type * _scale);

    /// <summary>The side a key stands for, or null. It goes by the key's place, so the number pad works without Num Lock.</summary>
    public static HangarPreviewSide? SideOf(InputEventKey key)
    {
        foreach (var side in Sides)
        {
            if (side.Key == key.PhysicalKeycode && side.Ctrl == key.IsCommandOrControlPressed())
            {
                return side.Side;
            }
        }

        return null;
    }

    public void Fit(float scale) => (_scale, CustomMinimumSize) = (scale, new Vector2(Radius, Radius) * 2f * scale);

    public override bool _HasPoint(Vector2 point) => point.DistanceTo(Middle) <= Radius * _scale;

    public override string _GetTooltip(Vector2 atPosition) => Sides.Where(s => s.Side == Under(atPosition)).Select(s => (s.Ctrl ? "Ctrl+" : string.Empty) + OS.GetKeycodeString(s.Key)).FirstOrDefault(string.Empty);

    public override void _Draw()
    {
        DrawCircle(Middle, Radius * _scale, new Color(PaintLook.Desk, 0.55f), antialiased: true);
        var under = _mouse is { } at ? Under(at) : null;
        var font = GetThemeDefaultFont();
        var ends = Ends();
        foreach (var end in ends)
        {
            bool near = end.Near > -0.01f;
            DrawLine(Middle, end.At, new Color(1f, 1f, 1f, near ? 0.6f : 0.2f), _scale, antialiased: true);
        }

        foreach (var end in ends)
        {
            bool near = end.Near > -0.01f, hot = end.Side == under;
            DrawRect(end.Box, hot ? PaintLook.Accent : near ? PaintLook.Panel.Lightened(0.12f) : PaintLook.Panel);
            DrawRect(end.Box, new Color(1f, 1f, 1f, near || hot ? 0.5f : 0.15f), filled: false);
            var from = end.Box.Position + (Around * _scale) + new Vector2(0f, font.GetAscent(TypeSize));
            DrawString(font, from, end.Text, fontSize: TypeSize, modulate: new Color(1f, 1f, 1f, near || hot ? 0.95f : 0.5f));
        }
    }

    /// <summary>The labels as they stand now, the nearest to the eye first. None lies over another.</summary>
    internal IReadOnlyList<(HangarPreviewSide Side, Vector2 At, Rect2 Box, float Near, string Text)> Ends()
    {
        var ends = new List<(HangarPreviewSide Side, Vector2 At, Rect2 Box, float Near, string Text)>();
        var axes = _camera.Axes;
        var font = GetThemeDefaultFont();
        foreach (var (side, line, way) in Sides.Where(s => s.Side != _camera.Side).Select(s => (s.Side, s.Line, Way: Toward(s.Side))).OrderByDescending(s => s.Way.Dot(axes.Z)))
        {
            string text = Lines.Text(line);
            var at = Middle + (new Vector2(way.Dot(axes.X), -way.Dot(axes.Y)) * Arm * _scale);
            var size = (font.GetStringSize(text, fontSize: TypeSize) + (Around * 2f * _scale)).Round();
            Rect2 Box(float down) => new((at - (size / 2f)).Round() + new Vector2(0f, down), size);

            // The nearest height that is free, one pixel off the others.
            float down = Enumerable.Range(0, (int)(Radius * 2f * _scale)).SelectMany(d => new[] { (float)d, -d }).First(d => !ends.Exists(e => e.Box.Grow(1f).Intersects(Box(d))));
            ends.Add((side, at + new Vector2(0f, down), Box(down), way.Dot(axes.Z), text));
        }

        return ends;
    }

    private static Vector3 Toward(HangarPreviewSide side)
    {
        var (yaw, pitch) = HangarPreviewCamera.Aim(side);
        return HangarPreviewCamera.Toward(yaw, pitch);
    }

    private HangarPreviewSide? Under(Vector2 at) => Ends().Where(e => e.Box.HasPoint(at)).Select(e => (HangarPreviewSide?)e.Side).FirstOrDefault();

    private void Take(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                var under = Under(button.Position);
                if (!button.Pressed && under is { } side && side == _pressed)
                {
                    Picked?.Invoke(side);
                }

                _pressed = button.Pressed ? under : null;
                break;
            case InputEventMouseMotion motion:
                _mouse = motion.Position;
                break;
            default:
                return;
        }

        QueueRedraw();
        AcceptEvent();
    }
}
