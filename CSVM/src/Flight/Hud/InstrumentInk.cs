using System;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>The lettering and marks of CSVM's own instruments. The letters are the engine's built-in face, which
/// ships with every build, emboldened and squeezed to an instrument dial's proportions.</summary>
public sealed class InstrumentInk
{
    private const float Narrow = 0.8f;
    private const float Bold = 0.7f;

    private readonly FontVariation _face = new() { BaseFont = ThemeDB.FallbackFont, VariationEmbolden = Bold };

    /// <summary>The target marker's diamond centred on <paramref name="at"/>, <paramref name="radius"/>
    /// units of <paramref name="unit"/> pixels from its centre to its top.</summary>
    public static void Diamond(CanvasItem into, Color ink, float unit, Vector2 at, float radius)
    {
        var up = new Vector2(0f, radius * unit);
        var across = new Vector2(radius * 0.8f * unit, 0f);
        Outlined(into, ink, unit, at - up, at + across, at + up, at - across);
    }

    /// <summary>A filled mark with a thin black edge, which keeps it legible on any dial.</summary>
    public static void Outlined(CanvasItem into, Color ink, float unit, params ReadOnlySpan<Vector2> corners)
    {
        into.DrawColoredPolygon(corners, ink, default, null);
        Span<Vector2> edge = stackalloc Vector2[corners.Length + 1];
        corners.CopyTo(edge);
        edge[^1] = corners[0];
        into.DrawPolyline(edge, Colors.Black, 1.5f * unit, antialiased: true);
    }

    /// <summary>Draws <paramref name="text"/> centred over <paramref name="baseline"/>, a point on its
    /// baseline, <paramref name="size"/> pixels tall, squeezed by <paramref name="squeeze"/> and turned
    /// by <paramref name="turn"/> radians about that point. It leaves <paramref name="into"/>'s draw
    /// transform at rest.</summary>
    public void Centred(CanvasItem into, string text, Vector2 baseline, float size, Color ink, float squeeze = 1f, float turn = 0f)
    {
        int px = Mathf.Max(1, Mathf.RoundToInt(size));
        float width = _face.GetStringSize(text, HorizontalAlignment.Left, -1f, px).X;
        into.DrawSetTransform(baseline, turn, new Vector2(Narrow * squeeze, 1f));
        into.DrawString(_face, new Vector2(-width / 2f, 0f), text, HorizontalAlignment.Left, -1f, px, ink);
        into.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}
