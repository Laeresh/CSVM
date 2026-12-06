using System;
using System.Collections.Generic;
using System.Globalization;
using CSVM.Display;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>A downed career captain's relaunch offer (zeppelin-travel decision 15). A line in the respawn
/// prompt's place names the respawn control and the seconds left. Once opened, the fit spare planes
/// list under it, the pick marked, over <see cref="OneRelaunch"/>. What it shows is the director's; this owns only the look. On the message layer, since the crash camera hides the HUD layer. Built by
/// <see cref="FlightHud.AttachRelaunch"/>.</summary>
public sealed partial class RelaunchHud : Control
{
    /// <summary>The line under the open list: the sortie allows one relaunch.</summary>
    public const string OneRelaunch = "One relaunch per sortie";

    private const int RefFontSize = 48;     // the prompt line's own size
    private const float RowPitch = 1.3f;    // one list row under the line, in the font's line heights

    // The prompt line's pale yellow for the line and the pick, a dimmer white for the other rows.
    private static readonly Color LineColor = new(1f, 1f, 64f / 255f);
    private static readonly Color RowColor = new(0.9f, 0.9f, 0.9f, 0.8f);

    /// <summary>The line drawn, empty for none.</summary>
    public ControlLine Line { get; private set; } = ControlLine.Empty;

    /// <summary>The list's rows, empty while it is closed.</summary>
    public IReadOnlyList<string> Rows { get; private set; } = Array.Empty<string>();

    /// <summary>The marked row, -1 for none.</summary>
    public int Pick { get; private set; } = -1;

    /// <summary>The offer's line with the whole seconds left. Closed, it names <paramref name="respawn"/>'s
    /// control, which opens the list (plain words where none is bound); open, the list's own countdown.</summary>
    public static ControlLine Offer(ControlLine respawn, bool open, float secondsLeft)
    {
        ArgumentNullException.ThrowIfNull(respawn);
        int seconds = Math.Max(0, (int)MathF.Ceiling(secondsLeft));
        if (open)
        {
            return ControlLine.Plain(string.Create(CultureInfo.InvariantCulture, $"Select a plane or fail the mission, {seconds} s"));
        }

        string tail = string.Create(CultureInfo.InvariantCulture, $" for a spare plane, {seconds} s");
        if (respawn.IsEmpty)
        {
            return ControlLine.Plain("Relaunch" + tail);
        }

        return respawn.Glyph is { } glyph
            ? ControlLine.Around(respawn.Prefix, tail, glyph)
            : ControlLine.Plain(respawn.Prefix + respawn.Words + tail);
    }

    /// <summary>The picked <paramref name="spare"/>'s line while its airframe is built.</summary>
    public static ControlLine Launching(string spare) => ControlLine.Plain("Launching " + spare);

    /// <summary>Shows <paramref name="line"/> over <paramref name="rows"/> with row
    /// <paramref name="pick"/> marked.</summary>
    public void Show(ControlLine line, IReadOnlyList<string> rows, int pick)
    {
        Line = line ?? ControlLine.Empty;
        Rows = rows ?? Array.Empty<string>();
        Pick = pick;
        QueueRedraw();
    }

    /// <summary>Shows nothing.</summary>
    public void Clear() => Show(ControlLine.Empty, Array.Empty<string>(), -1);

    public override void _Process(double delta)
    {
        // Track the pane, the per-frame resize every pane HUD does.
        Position = Vector2.Zero;
        Size = GetViewportRect().Size;
    }

    public override void _Draw()
    {
        float s = Line.IsEmpty || Size.Y <= 0f ? 0f : HudMetrics.Scale(this);
        if (s <= 0f)
        {
            return;
        }

        var font = GetThemeDefaultFont();
        int fontSize = Mathf.Max(1, Mathf.RoundToInt(RefFontSize * s * HudMetrics.StatusTextScale));
        var at = PromptLine.LineAnchor(Size);
        var left = new Vector2(at.X - (Line.Width(font, fontSize) / 2f), at.Y);
        if (Line.Glyph == null)
        {
            // The font's own call, as the rows draw, so a suite's frameless shot can draw a plain line.
            MarkerDraw.Text(this, font, left + new Vector2(0f, font.GetAscent(fontSize)), Line.Text, fontSize, LineColor);
        }
        else
        {
            Line.Draw(this, font, fontSize, left, LineColor);
        }

        for (int i = 0; i <= Rows.Count && Rows.Count > 0; i++)
        {
            string row = i == Rows.Count ? OneRelaunch : i == Pick ? $"> {Rows[i]} <" : Rows[i];
            float width = font.GetStringSize(row, HorizontalAlignment.Left, -1f, fontSize).X;
            var rowAt = new Vector2(at.X - (width / 2f), at.Y + font.GetAscent(fontSize) + ((i + 1) * RowPitch * font.GetHeight(fontSize)));
            MarkerDraw.Text(this, font, rowAt + Vector2.One, row, fontSize, MarkerDraw.Shadow);
            MarkerDraw.Text(this, font, rowAt, row, fontSize, i == Pick ? LineColor : RowColor);
        }
    }
}
