using System;
using System.Collections.Generic;
using CSVM.Display;
using CSVM.Extraction;
using CSVM.Flight.Modes;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>A voice subtitle: the clip's words after the speaker's name, centred at the foot of the
/// pane, its top, or nowhere (<see cref="CSVM.Utils.SubtitlesSetting"/>).
/// The mission radio and the briefing narration each feed one. It draws, and shows, only a clip the
/// subtitle table carries, so a launch with no subtitle folder draws nothing. Every pane carries
/// its own copy over the one shared radio. Table format: docs/formats/sounds.md "Subtitles".</summary>
public sealed partial class SubtitleLine : Control
{
    // TUNE: remake layout, nothing to decode. The last line sits at 86 % of the pane height and
    // wraps at 70 % of its width. The font is the respawn prompt's 16 px cell less a fifth. Under
    // High the first line hangs RefGap below the pane's top block (TopBlockEnd), in the HUD's own
    // scale, so a split pane keeps the gap. A line keeps the same gap to a dial column beside it.
    private const float BaseFraction = 0.86f;
    private const float RefGap = 12f;
    private const float WidthFraction = 0.7f;
    private const int RefFontSize = 40;
    private const int RefOutline = 6;

    // TUNE: how a High caption meets the dial columns (TopWidth). A column narrows it when it stands
    // level with the first ReachLines lines, some 140 letters between the dials. The width never falls
    // below MinWidthLines line heights, some 26 letters. ⚠ Do not lower MinWidthLines: in a 4P pane text of 1.5x
    // and more would then run long captions off the pane's top.
    private const int ReachLines = 4;
    private const float MinWidthLines = 10f;

    // The prompt line's pale yellow for an untagged name, so a speaker reads as HUD chrome.
    // Remake-only: a tagged name takes its allegiance's colour, light enough to read on the outline.
    // Neutral is a deeper gold than the untagged yellow so the two stay apart.
    private static readonly Color SpeakerColor = new(1f, 1f, 64f / 255f);
    private static readonly Color FriendColor = new(0.45f, 0.7f, 1f);
    private static readonly Color EnemyColor = new(1f, 0.35f, 0.3f);
    private static readonly Color NeutralColor = new(1f, 0.8f, 0.15f);
    private static readonly Color TextColor = new(1f, 1f, 1f);
    private static readonly Color OutlineColor = new(0f, 0f, 0f, 0.85f);

    private static readonly HudElement[] DialColumns = { HudElement.LeftDials, HudElement.RightDials };

    private readonly Func<(string? Wav, double At, string? Speaker)> _playing;
    private readonly Subtitles _table;
    private Subtitles.Line? _line;
    private bool _top;

    /// <summary>A subtitle worded from <paramref name="table"/>. The source gives the WAV sounding
    /// (null for none), the seconds played into it, and who speaks it where the table names nobody.
    /// </summary>
    public SubtitleLine(Func<(string? Wav, double At, string? Speaker)> playing, Subtitles table)
    {
        _playing = playing;
        _table = table;
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
    }

    /// <summary>Where the caption goes in a pane of the given size. It centres across the
    /// rectangle, wraps at its width and ends on its bottom edge. Null takes the flight layout.</summary>
    public Func<Vector2, Rect2>? Area { get; init; }

    /// <summary>The status lines the flight's HUD can stack under the compass, which a High caption
    /// stays below. Set once at the build, so nothing that draws or goes moves a caption.</summary>
    public int StatusLines { get; init; } = 1;

    /// <summary>The caption this frame draws, or null for none: the readback a suite asserts.</summary>
    public string? Caption => _line is { } line ? Compose(line) : null;

    /// <summary>A canvas layer of number <paramref name="layer"/> holding one subtitle over
    /// <paramref name="playing"/>, laid out in <paramref name="area"/> (null for the flight layout)
    /// under <paramref name="statusLines"/> status lines.</summary>
    public static CanvasLayer OnLayer(int layer, string name, Func<(string? Wav, double At, string? Speaker)> playing,
        Subtitles table, Func<Vector2, Rect2>? area = null, int statusLines = 1)
    {
        var canvas = new CanvasLayer { Layer = layer, Name = name };
        canvas.AddChild(new SubtitleLine(playing, table) { Area = area, StatusLines = statusLines, Visible = false });
        return canvas;
    }

    /// <summary>The table's line with <paramref name="speaker"/> standing in for a name it lacks:
    /// a combat bark is a pilot's voice take, named by the aircraft speaking it.</summary>
    public static Subtitles.Line? Named(Subtitles.Line? line, string? speaker) =>
        line is { Speaker: null } bare && speaker is { Length: > 0 } ? bare with { Speaker = speaker } : line;

    /// <summary>One line as it reads: the speaker's name and a colon before the words.</summary>
    public static string Compose(Subtitles.Line line) =>
        line.Speaker is { } who ? $"{who}: {line.Text}" : line.Text;

    /// <summary>The colour a speaker's name is drawn in: its allegiance's, or the HUD's pale yellow
    /// untagged.</summary>
    public static Color NameColor(Subtitles.Allegiance? allegiance) => allegiance switch
    {
        Subtitles.Allegiance.Friend => FriendColor,
        Subtitles.Allegiance.Enemy => EnemyColor,
        Subtitles.Allegiance.Neutral => NeutralColor,
        _ => SpeakerColor,
    };

    /// <summary>Where a pane's top block ends at HUD scale <paramref name="s"/>, whatever of it draws
    /// now: the last of <paramref name="statusLines"/> status lines, each <paramref name="statusHeight"/>
    /// tall. A split pane is too short for a caption above the message stack. There the stack's last
    /// slot, a line <paramref name="messageHeight"/> tall, counts where it reaches lower.</summary>
    public static float TopBlockEnd(Vector2 pane, Vector2 window, int statusLines, float s, float statusHeight, float messageHeight)
    {
        float status = StuntRunHud.LineTop(statusLines - 1, s, statusHeight) + statusHeight;
        return HudMetrics.IsSplitPane(pane, window)
            ? Mathf.Max(status, HudMessages.SlotAnchor(pane, HudMessages.Slots - 1, s).Y + messageHeight)
            : status;
    }

    /// <summary>The first line's baseline at HUD scale <paramref name="s"/>. At the bottom the last of
    /// <paramref name="lines"/> lines sits on <paramref name="areaBottom"/> and the block grows up. At
    /// the top it hangs <c>RefGap</c> below <paramref name="blockEnd"/> and grows down, raised only
    /// where it would run past that same foot.</summary>
    public static float FirstBaseline(bool top, float s, float blockEnd, float areaBottom, int lines, float pitch,
        float ascent)
    {
        float low = areaBottom - ((lines - 1) * pitch);
        return top ? Mathf.Min(low, blockEnd + (RefGap * s) + ascent) : low;
    }

    /// <summary>The width a High caption wraps at, the flight layout's own. Its lines hang from
    /// <paramref name="blockEnd"/>, and stay <c>RefGap</c> inside a dial column that
    /// <paramref name="layout"/> stands level with them. ⚠ Do not ask whether the dials draw or how
    /// long the caption is. A view change would then re-wrap it while someone speaks, and one speech's
    /// captions would come in two widths.
    /// A width too narrow to read in is not taken, and the dials are drawn over.</summary>
    public static float TopWidth(Vector2 pane, Vector2 window, HudLayout? layout, float s, float blockEnd, float pitch)
    {
        var box = HudMetrics.ReadingBox(pane, window);
        float top = blockEnd + (RefGap * s);
        float middle = pane.X / 2f;
        float wide = pane.X * WidthFraction;
        float width = wide;
        foreach (var element in DialColumns)
        {
            var dials = HudLayoutPlacement.Place(element, layout, box, pane, s);
            if (dials.Position.Y < top + (ReachLines * pitch) && dials.End.Y > top)
            {
                float side = Mathf.Max(middle - dials.End.X, dials.Position.X - middle);
                width = Mathf.Min(width, 2f * (side - (RefGap * s)));
            }
        }

        return width < MinWidthLines * pitch ? wide : width;
    }

    /// <summary>Splits <paramref name="text"/> at spaces, and between Japanese characters, into lines no wider than
    /// <paramref name="maxWidth"/> by <paramref name="width"/>. A word wider than that keeps a line
    /// of its own rather than being cut.</summary>
    public static List<string> Wrap(string text, float maxWidth, Func<string, float> width)
    {
        var lines = new List<string>();
        string current = string.Empty;
        foreach (var (word, spaced) in LineBreaks.Pieces(text))
        {
            if (word.Length == 0)
            {
                continue;
            }

            string joined = current.Length == 0 ? word : current + (spaced ? " " : string.Empty) + word;
            if (current.Length > 0 && width(joined) > maxWidth)
            {
                lines.Add(current);
                joined = word;
            }

            current = joined;
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        return lines;
    }

    public override void _Process(double delta)
    {
        Position = Vector2.Zero;
        Size = GetViewportRect().Size;
        var (wav, at, speaker) = _playing();
        var line = SubtitlesSetting.Word == SubtitlesSetting.Off ? null : Named(_table.At(wav, at), speaker);
        bool top = Area == null && SubtitlesSetting.Word == SubtitlesSetting.High;
        if (line == _line && top == _top)
        {
            return;
        }

        _line = line;
        _top = top;
        // Hidden while silent: the headset's HUD panel shows while any layer on it holds a visible item.
        Visible = line != null;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float s = Size.Y <= 0f ? 0f : HudMetrics.Scale(this);
        if (_line is not { } line || s <= 0f)
        {
            return;
        }

        var font = GetThemeDefaultFont();
        int size = Mathf.Max(1, Mathf.RoundToInt(RefFontSize * s * HudMetrics.StatusTextScale));
        int outline = Mathf.Max(1, Mathf.RoundToInt(RefOutline * s));
        float Width(string t) => font.GetStringSize(t, HorizontalAlignment.Left, -1, size).X;
        var area = Area?.Invoke(Size)
            ?? new Rect2(Size.X * (1f - WidthFraction) / 2f, 0f, Size.X * WidthFraction, Size.Y * BaseFraction);
        float pitch = font.GetHeight(size);
        var window = HudMetrics.WindowSize(this);
        float block = TopBlockEnd(Size, window, StatusLines, s,
            font.GetHeight(StuntRunHud.StatusFontSize(s)), font.GetHeight(HudMessages.FontSize(s)));
        float wrap = _top ? TopWidth(Size, window, HudLayoutEditor.Active(), s, block, pitch) : area.Size.X;
        var lines = Wrap(Compose(line), wrap, Width);
        float y = FirstBaseline(_top, s, block, area.End.Y, lines.Count, pitch, font.GetAscent(size));
        float middle = area.Position.X + (area.Size.X / 2f);
        string head = line.Speaker is { } who ? who + ":" : string.Empty;
        for (int i = 0; i < lines.Count; i++, y += pitch)
        {
            string text = lines[i];
            var at = new Vector2(middle - (Width(text) / 2f), y);
            DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1, size, outline, OutlineColor);
            // The name colours only where the wrap left it whole at the head of the first line.
            if (i == 0 && head.Length > 0 && text.StartsWith(head, StringComparison.Ordinal))
            {
                DrawString(font, at, head, HorizontalAlignment.Left, -1, size, NameColor(line.Allegiance));
                DrawString(font, at + new Vector2(Width(head), 0f), text[head.Length..],
                    HorizontalAlignment.Left, -1, size, TextColor);
                continue;
            }

            DrawString(font, at, text, HorizontalAlignment.Left, -1, size, TextColor);
        }
    }
}
