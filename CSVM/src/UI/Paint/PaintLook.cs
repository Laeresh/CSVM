using System;
using System.Linq;
using CSVM.UI.Menu;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>The paint editor's plain dark look, its type and margins sized to the window: 1 at 1280x720, 3 at 3840x2160.</summary>
internal static class PaintLook
{
    /// <summary>The text size at scale 1.</summary>
    public const int TypeSize = 14;

    /// <summary>What one notch of the wheel zooms a view by.</summary>
    public const float WheelStep = 1.2f;

    private static readonly Color Ink = new(0.9f, 0.9f, 0.9f);

    public static Color Desk { get; } = new(0.13f, 0.14f, 0.15f);

    public static Color Panel { get; } = new(0.19f, 0.2f, 0.215f);

    /// <summary>What has the focus or the mouse.</summary>
    public static Color Accent { get; } = new(0.36f, 0.62f, 0.9f);

    /// <summary>The outline of a surface or a place on the plane.</summary>
    public static Color Place { get; } = new(1f, 0.85f, 0.2f);

    /// <summary>The scale a window of <paramref name="size"/> takes. It goes in steps, since a new theme takes some 50 ms and a
    /// window that is dragged larger passes every size.</summary>
    public static float ScaleFor(Vector2 size) => Math.Clamp(MathF.Floor(Math.Min(size.X / 1280f, size.Y / 720f) * 16f) / 16f, 0.75f, 6f);

    public static Theme ThemeFor(float scale)
    {
        int Px(float length) => Math.Max(1, Mathf.RoundToInt(length * scale));
        StyleBoxFlat Box(Color fill, Color edge, float across = 8f, float down = 4f, float border = 1f)
        {
            var box = new StyleBoxFlat { BgColor = fill, BorderColor = edge };
            box.SetBorderWidthAll(border > 0f ? Px(border) : 0);
            box.SetCornerRadiusAll(Px(3f));
            (box.ContentMarginLeft, box.ContentMarginRight, box.ContentMarginTop, box.ContentMarginBottom) = (Px(across), Px(across), Px(down), Px(down));
            return box;
        }

        var theme = new Theme { DefaultFontSize = Px(TypeSize), DefaultBaseScale = scale };
        var edge = new Color(0.36f, 0.37f, 0.39f);
        var field = new Color(0.1f, 0.11f, 0.12f);
        var focus = Box(Colors.Transparent, Accent, border: 2f);
        focus.DrawCenter = false;
        foreach (string type in new[] { "Button", "OptionButton", "ColorPickerButton" })
        {
            theme.SetStylebox("normal", type, Box(new Color(0.26f, 0.27f, 0.29f), edge));
            theme.SetStylebox("hover", type, Box(new Color(0.32f, 0.33f, 0.36f), edge));
            theme.SetStylebox("pressed", type, Box(new Color(0.2f, 0.36f, 0.54f), Accent));
            theme.SetStylebox("disabled", type, Box(new Color(0.2f, 0.21f, 0.22f), new Color(edge, 0.4f)));
            theme.SetStylebox("focus", type, focus);
            theme.SetColor("font_color", type, Ink);
            theme.SetColor("font_disabled_color", type, new Color(Ink, 0.35f));
        }

        theme.SetStylebox("hover_pressed", "Button", Box(new Color(0.24f, 0.42f, 0.62f), Accent));
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
        {
            theme.SetStylebox(state, "CheckBox", Box(Colors.Transparent, Colors.Transparent, 0f));
        }

        theme.SetStylebox("focus", "CheckBox", focus);
        theme.SetStylebox("normal", "LineEdit", Box(field, edge));
        theme.SetStylebox("focus", "LineEdit", focus);
        theme.SetStylebox("panel", "ItemList", Box(field, edge, 4f));
        theme.SetStylebox("focus", "ItemList", focus);
        theme.SetStylebox("panel", "PanelContainer", Box(Panel, Panel, 8f, 8f, 0f));
        theme.SetStylebox("panel", "AcceptDialog", Box(Panel, Panel, 14f, 12f, 0f));
        theme.SetStylebox("panel", "PopupMenu", Box(Panel, edge, 6f));
        theme.SetStylebox("panel", "PopupPanel", Box(Panel, edge, 8f, 8f));
        theme.SetConstant("v_separation", "ItemList", Px(5f));
        theme.SetConstant("v_separation", "PopupMenu", Px(6f));
        theme.SetConstant("separation", "VBoxContainer", Px(6f));
        theme.SetConstant("separation", "HBoxContainer", Px(6f));
        theme.SetConstant("h_separation", "GridContainer", Px(12f));
        theme.SetConstant("v_separation", "GridContainer", Px(8f));
        theme.SetConstant("buttons_separation", "AcceptDialog", Px(8f));
        theme.SetConstant("title_height", "Window", Px(26f));
        theme.SetFontSize("title_font_size", "Window", Px(TypeSize));
        theme.SetColor("font_color", "Label", Ink);
        foreach (var (icon, type) in new[]
        {
            ("arrow", "OptionButton"), ("close", "Window"), ("close_pressed", "Window"),
            ("radio_checked", "PopupMenu"), ("radio_unchecked", "PopupMenu"),
            ("grabber", "HSlider"), ("grabber_highlight", "HSlider"), ("checked", "CheckBox"), ("unchecked", "CheckBox"),
        })
        {
            // A theme's base scale leaves the engine's own icons at their size. The headless renderer has no picture to give.
            if (ThemeDB.GetDefaultTheme().GetIcon(icon, type)?.GetImage() is { } picture && !picture.IsEmpty())
            {
                picture.Resize(Px(picture.GetWidth()), Px(picture.GetHeight()), Image.Interpolation.Cubic);
                theme.SetIcon(icon, type, TextureUpload.Create(picture));
            }
        }

        // The dialogs' frame, which Godot draws outside the window's own rect and gives a fixed margin.
        var frame = new StyleBoxFlat { BgColor = new Color(0.25f, 0.25f, 0.25f) };
        frame.SetCornerRadiusAll(Px(3f));
        (frame.ExpandMarginLeft, frame.ExpandMarginRight, frame.ExpandMarginTop, frame.ExpandMarginBottom) = (Px(8f), Px(8f), Px(32f), Px(6f));
        theme.SetStylebox("embedded_border", "Window", frame);
        theme.SetStylebox("embedded_unfocused_border", "Window", frame);
        theme.SetConstant("arrow_margin", "OptionButton", Px(4f));
        theme.SetConstant("close_h_offset", "Window", Px(18f));
        theme.SetConstant("close_v_offset", "Window", Px(24f));
        return theme;
    }

    /// <summary>A line that shows on any ground.</summary>
    public static void Edge(CanvasItem on, Vector2[] points)
    {
        on.DrawPolyline(points, new Color(0f, 0f, 0f, 0.55f), 3f);
        on.DrawPolyline(points, Colors.White, 1f);
    }

    /// <summary>A closed shape, filled up to its <paramref name="hole"/> and edged. The hole has as many points as the
    /// shape.</summary>
    public static void Shape(CanvasItem on, Vector2[] points, Color colour, Vector2[]? hole)
    {
        var edge = points.Append(points[0]).ToArray();
        var inner = hole?.Append(hole[0]).ToArray();
        var middle = points.Aggregate(Vector2.Zero, (sum, p) => sum + p) / points.Length;
        for (int i = 0; i < points.Length; i++)
        {
            // Piece by piece, since the engine logs an error for a polygon without an area.
            var part = inner == null ? new[] { edge[i], edge[i + 1], middle } : new[] { edge[i], edge[i + 1], inner[i + 1], inner[i] };
            on.DrawPrimitive(part, Array.ConvertAll(part, _ => colour), part);
        }

        Edge(on, edge);
        if (inner != null)
        {
            Edge(on, inner);
        }
    }

    /// <summary>The control laid over all of its parent.</summary>
    public static T Filled<T>(this T control)
        where T : Control
    {
        control.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        return control;
    }

    /// <summary>A button that calls <paramref name="press"/>.</summary>
    public static Button Press(string text, Action press)
    {
        var button = new Button { Text = text };
        button.Pressed += press;
        return button;
    }
}
