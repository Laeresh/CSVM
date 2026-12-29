using System;
using CSVM.Display;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>
/// CSVM's own heading tape, drawn in place of <see cref="CompassTape"/> while
/// <see cref="InstrumentsSetting"/> is New: a framed card with letters, numbers and the exact heading
/// in a counter window. Headings increase to the RIGHT, the modern order, so East stands right of
/// North; the original's card runs the other way. The housing is an SVG written by
/// <c>data/hud/render_instruments.py</c>. It and the card are drawn at the pane's own size.
/// </summary>
public sealed partial class HeadingTape : Control
{
    // The housing's geometry in SVG units, as render_instruments.py draws it, from the card window's
    // top centre.
    internal const float CardWidth = 400f, CardHeight = 50f;
    internal const float Lip = 11f, Side = 25f, Tab = 39f;

    // ⚠ Keep the housing's bottom above reference pixel 100: the run and match status lines start
    // there (StuntRunHud, VersusStatusLine), and High subtitles below them.
    internal const float RefTopMargin = 6f;
    internal const float RefUnit = 0.9f; // reference pixels per SVG unit
    internal const float RefWidth = (CardWidth + (2f * Side)) * RefUnit;
    internal const float RefHeight = (CardHeight + Lip + Tab) * RefUnit;

    // The card is a drum seen edge-on, as the original's is, and a mark past this limit is off it.
    internal const float DrumRadius = CardWidth / 2f * 0.985f;
    internal const float LimitDeg = 80f;
    private const float Pad = 2f; // round the SVG, for its outline
    private const float FadeGain = 1.35f, FadePower = 1.3f;
    private const float VignetteShare = 0.2f; // of the card's width, at each end

    private const float LetterSize = 24f, NumberSize = 17f, CounterSize = 22f;
    private const float CounterPitch = 14f; // between the counter's digits

    // The target's diamond, and the arrow that takes its place at the card's nearer end past the limit.
    private const float MarkerLimitDeg = 75f;
    private const float MarkerRadius = 8f, MarkerRise = 10f; // its half height, and its centre above the card's foot
    private const float ArrowX = (CardWidth / 2f) - 14f;

    private static readonly Color Cream = new("e3dfb4");
    private static readonly Color Lubber = new("e8422c");
    private static readonly string[] Letters = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
    private static readonly string[] Digits = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

    // Each degree's three digits once written, since the card and its counter are drawn every frame.
    private static readonly string?[] Counters = new string?[360];

    private readonly HudSvg _housing;
    private readonly InstrumentInk _text = new();

    private HeadingTape(HudSvg housing)
    {
        _housing = housing;
    }

    /// <summary>The heading under the centre line in degrees, 0 north and 90 east
    /// (<see cref="CompassTape.ReadingDeg"/>), fed by <see cref="FlightHud.Draw"/>.</summary>
    public float HeadingDeg { get; set; }

    /// <summary>The selected target's bearing on the tape's own scale and its marker's colour, or null
    /// with nothing selected. Fed by <see cref="FlightHud.Draw"/>.</summary>
    public (float Deg, Color Ink)? Target { get; set; }

    /// <summary>The HUD layout the tape stands by, null for its own place at the pane's top centre.
    /// Set by <see cref="FlightHud.SetHudLayout"/>.</summary>
    public HudLayout? Layout { get; set; }

    /// <summary>The tape, or null when its housing is missing from the build.</summary>
    public static HeadingTape? Build() =>
        HudSvg.Load("heading_tape") is { } housing
            ? new HeadingTape(housing)
            {
                MouseFilter = MouseFilterEnum.Ignore,
                FocusMode = FocusModeEnum.None,
                Visible = false, // until FlightHud.FollowInstruments shows it
            }
            : null;

    /// <summary>Where a heading <paramref name="markDeg"/> stands on the card while the nose reads
    /// <paramref name="headingDeg"/>, in SVG units right of the centre line, or null off its ends.</summary>
    public static float? CardX(float markDeg, float headingDeg)
    {
        float off = Offset(markDeg, headingDeg);
        return Mathf.Abs(off) < LimitDeg ? DrumRadius * Mathf.Sin(Mathf.DegToRad(off)) : null;
    }

    /// <summary>Where a target at <paramref name="bearingDeg"/> is marked, in SVG units right of the
    /// centre line. A target off the card is an arrow at the nearer end.</summary>
    public static (float X, bool Off) MarkerAt(float bearingDeg, float headingDeg)
    {
        float off = Offset(bearingDeg, headingDeg);
        return Mathf.Abs(off) <= MarkerLimitDeg
            ? (DrumRadius * Mathf.Sin(Mathf.DegToRad(off)), false)
            : (off < 0f ? -ArrowX : ArrowX, true);
    }

    /// <summary>The counter's three digits for <paramref name="headingDeg"/>.</summary>
    public static string Counter(float headingDeg)
    {
        int degree = Mathf.PosMod(Mathf.RoundToInt(headingDeg), 360);
        return Counters[degree] ??= degree.ToString("000", System.Globalization.CultureInfo.InvariantCulture);
    }

    public override void _Process(double delta)
    {
        var rect = HudLayoutPlacement.Place(HudElement.CompassTape, Layout,
            HudMetrics.ReadingBox(this), GetViewportRect().Size, HudMetrics.Scale(this));
        Position = rect.Position;
        Size = rect.Size;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float unit = HudMetrics.Scale(this) * RefUnit;
        if (unit <= 0f || _housing.At(unit) is not { } housing)
        {
            return;
        }

        var snap = Position.Round() - Position; // the housing is drawn pixel for pixel
        DrawTexture(housing, snap + (new Vector2(-Pad, -Pad) * unit));
        var top = snap + (new Vector2((CardWidth / 2f) + Side, Lip) * unit); // the card window's top centre
        for (int mark = 0; mark < 360; mark += 5)
        {
            DrawMark(top, unit, mark);
        }

        DrawVignette(top, unit);
        DrawLine(top + (new Vector2(0f, CardHeight - 19f) * unit), top + (new Vector2(0f, CardHeight) * unit), Lubber, 3f * unit);
        DrawTarget(top, unit);
        string counter = Counter(HeadingDeg);
        for (int i = 0; i < counter.Length; i++)
        {
            _text.Centred(this, Digits[counter[i] - '0'], top + (new Vector2((i - 1) * CounterPitch, CardHeight + 27f) * unit),
                CounterSize * unit, Cream);
        }
    }

    // Degrees from the nose to a mark, -180 to 180, right positive.
    private static float Offset(float markDeg, float headingDeg) => Mathf.Wrap(markDeg - headingDeg, -180f, 180f);

    private void DrawMark(Vector2 top, float unit, int mark)
    {
        if (CardX(mark, HeadingDeg) is not { } x)
        {
            return;
        }

        float squeeze = Mathf.Cos(Mathf.DegToRad(Offset(mark, HeadingDeg)));
        var ink = new Color(Cream, Mathf.Min(1f, FadeGain * Mathf.Pow(squeeze, FadePower)));
        bool octant = mark % 45 == 0, numbered = mark % 30 == 0;
        float length = octant || numbered ? 0.36f : mark % 10 == 0 ? 0.26f : 0.16f;
        var foot = top + (new Vector2(x, CardHeight - 1f) * unit);
        DrawLine(foot, foot - new Vector2(0f, CardHeight * length * unit), ink,
            (octant || numbered ? 2.4f : 1.5f) * Mathf.Max(0.25f, squeeze) * unit, antialiased: true);
        if (octant)
        {
            _text.Centred(this, Letters[mark / 45], top + (new Vector2(x, 24f) * unit), LetterSize * unit, ink, squeeze);
        }
        else if (numbered)
        {
            _text.Centred(this, Counter(mark), top + (new Vector2(x, 23f) * unit), NumberSize * unit,
                new Color(ink, ink.A * 0.85f), squeeze);
        }
    }

    private void DrawTarget(Vector2 top, float unit)
    {
        if (Target is not { } target)
        {
            return;
        }

        var (x, off) = MarkerAt(target.Deg, HeadingDeg);
        var at = top + (new Vector2(x, CardHeight - MarkerRise) * unit);
        if (off)
        {
            float tip = Mathf.Sign(x) * MarkerRadius * unit;
            InstrumentInk.Outlined(this, target.Ink, unit, at + new Vector2(tip, 0f),
                at + new Vector2(-tip, -MarkerRadius * unit), at + new Vector2(-tip, MarkerRadius * unit));
        }
        else
        {
            InstrumentInk.Diamond(this, target.Ink, unit, at, MarkerRadius);
        }
    }

    // The card darkening into the housing at both ends.
    private void DrawVignette(Vector2 top, float unit)
    {
        ReadOnlySpan<Color> dark = [Colors.Black, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f), Colors.Black];
        for (int side = -1; side <= 1; side += 2)
        {
            float outer = side * CardWidth / 2f, inner = outer * (1f - (2f * VignetteShare));
            ReadOnlySpan<Vector2> end =
            [
                top + (new Vector2(outer, 0f) * unit), top + (new Vector2(inner, 0f) * unit),
                top + (new Vector2(inner, CardHeight) * unit), top + (new Vector2(outer, CardHeight) * unit),
            ];
            DrawPolygon(end, dark, default, null);
        }
    }
}
