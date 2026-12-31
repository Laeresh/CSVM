using System;
using CSVM.Display;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>
/// The artificial horizon of the outside views (<see cref="HorizonGaugeSetting"/>), a remake-only aid
/// at the pane's bottom centre. A blue and brown ball with pitch lines turns under a fixed bank scale. Under Horizon + Compass a heading ring turns round it, East clockwise of North, and
/// carries the target's bearing in the tape's place. Bezel and glass are SVGs written by
/// <c>data/hud/render_instruments.py</c>; the ball and the ring are drawn at the pane's own size.
/// </summary>
public sealed partial class HorizonGauge : Control
{
    // The two SVGs' radii, as render_instruments.py draws them, and the room round each picture.
    private const float SvgBezelRadius = 85f, SvgBallRadius = 70f;
    private const float SvgBezelPad = 2f, SvgGlassPad = 4f;

    // ⚠ Keep the ring's top no higher than Low subtitles' last line, 86 % of the pane's height
    // (SubtitleLine). Both sizes share the bottom margin, so one placement holds for either.
    private const float PlainRadius = 85f, PlainBall = 70f;
    private const float RingRadius = 97f, RingBall = 64f;

    private const float LadderStep = 10f;        // degrees between pitch lines
    private const int LadderLines = 8;           // above and below the horizon
    private const float DegreesShown = 32f;      // from the ball's centre to its rim
    private const float LadderTextSize = 12f, LetterSize = 21f, RingNumberSize = 15f;
    private const int RimPoints = 48;

    private static readonly Color Sky = new("9fb0ad");
    private static readonly Color Ground = new("4a3826");
    private static readonly Color Line = new("fffbe6");
    private static readonly Color Dark = new("16140f");
    private static readonly Color Cream = new("e3dfb4");
    private static readonly Color Pointer = new("f0c040");
    private static readonly string[] Cardinals = { "N", "E", "S", "W" };

    private readonly HudSvg _bezel;
    private readonly HudSvg _glass;
    private readonly InstrumentInk _ink = new();

    private HorizonGauge(HudSvg bezel, HudSvg glass)
    {
        _bezel = bezel;
        _glass = glass;
    }

    /// <summary>The gauge's radius in reference pixels, the larger one while it carries the ring.</summary>
    public static float RefRadius => HorizonGaugeSetting.Ring ? RingRadius : PlainRadius;

    /// <summary>The aircraft's own attitude, as <see cref="GaugeCluster.HorizonAngles"/> decodes it,
    /// never the camera's. Fed by <see cref="FlightHud.Draw"/>.</summary>
    public (float PitchRad, float RollRad) Attitude { get; set; }

    /// <summary>The heading under the ring's pointer, the tape's own number.</summary>
    public float HeadingDeg { get; set; }

    /// <summary>The selected target's bearing and marker colour, as <see cref="HeadingTape.Target"/>.</summary>
    public (float Deg, Color Ink)? Target { get; set; }

    /// <summary>The HUD layout the gauge stands by, null for its own place at the bottom centre. Set by
    /// <see cref="FlightHud.SetHudLayout"/>.</summary>
    public HudLayout? Layout { get; set; }

    /// <summary>The gauge, or null when either picture is missing from the build.</summary>
    public static HorizonGauge? Build() =>
        HudSvg.Load("horizon_bezel") is { } bezel && HudSvg.Load("horizon_glass") is { } glass
            ? new HorizonGauge(bezel, glass)
            {
                MouseFilter = MouseFilterEnum.Ignore,
                FocusMode = FocusModeEnum.None,
                Visible = false, // until FlightHud.FollowInstruments shows it
            }
            : null;

    /// <summary>A ball point on the dial, x right and y down from the centre, in
    /// ball radii. <paramref name="along"/> runs along the
    /// horizon, <paramref name="aboveDeg"/> degrees above it. A right bank raises the horizon's right end and
    /// a climb lowers the line, as a window in the panel would show.</summary>
    public static Vector2 BallPoint(float along, float aboveDeg, (float PitchRad, float RollRad) attitude) =>
        new Vector2(along, (Mathf.RadToDeg(attitude.PitchRad) - aboveDeg) / DegreesShown).Rotated(attitude.RollRad);

    /// <summary>How far a ring mark for <paramref name="markDeg"/> stands clockwise of the fixed
    /// pointer, in radians.</summary>
    public static float RingTurn(float markDeg, float headingDeg) => Mathf.DegToRad(markDeg - headingDeg);

    public override void _Process(double delta)
    {
        var rect = HudLayoutPlacement.Place(HudElement.HorizonGauge, Layout,
            HudMetrics.ReadingBox(this), GetViewportRect().Size, HudMetrics.Scale(this));
        Position = rect.Position;
        Size = rect.Size;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float unit = HudMetrics.Scale(this);
        bool ring = HorizonGaugeSetting.Ring;
        float ball = (ring ? RingBall : PlainBall) * unit;
        var centre = Size / 2f;
        if (unit <= 0f || _bezel.At(RefRadius * unit / SvgBezelRadius) is not { } bezel
            || _glass.At(ball / SvgBallRadius) is not { } glass)
        {
            return;
        }

        DrawTextureRect(bezel, Around(centre, RefRadius * unit * (1f + (SvgBezelPad / SvgBezelRadius))), tile: false);
        DrawBall(centre, ball, unit);
        DrawTextureRect(glass, Around(centre, ball * (1f + (SvgGlassPad / SvgBallRadius))), tile: false);
        DrawBankPointer(centre, ball, unit);
        if (ring)
        {
            DrawRing(centre, unit);
        }
    }

    private static Rect2 Around(Vector2 centre, float radius) =>
        new(centre - new Vector2(radius, radius), new Vector2(radius, radius) * 2f);

    // The sky's disc, the ground's share of it, and the pitch lines cut to the rim.
    private void DrawBall(Vector2 centre, float radius, float unit)
    {
        DrawCircle(centre, radius, Sky, filled: true, width: -1f, antialiased: false);
        float horizon = Mathf.RadToDeg(Attitude.PitchRad) / DegreesShown; // below the centre, in radii
        if (horizon <= -1f)
        {
            DrawCircle(centre, radius, Ground, filled: true, width: -1f, antialiased: false);
        }
        else if (horizon < 1f)
        {
            float from = Mathf.Asin(horizon);
            Span<Vector2> rim = stackalloc Vector2[RimPoints];
            for (int i = 0; i < RimPoints; i++)
            {
                float angle = Mathf.Lerp(from, Mathf.Pi - from, i / (RimPoints - 1f)) + Attitude.RollRad;
                rim[i] = centre + (Vector2.FromAngle(angle) * radius);
            }

            DrawColoredPolygon(rim, Ground, default, null);
        }

        Rung(centre, radius, 0f, 1f, Line, 2.5f * unit);
        for (int i = 1; i <= LadderLines; i++)
        {
            bool numbered = i % 2 == 0;
            float half = (numbered ? 22f : 13f) / PlainBall;
            for (int side = 1; side >= -1; side -= 2)
            {
                float above = side * i * LadderStep;
                var ink = side > 0 ? Dark : Line;
                Rung(centre, radius, above, half, ink, 2.2f * unit);
                if (numbered)
                {
                    RungNumber(centre, radius, above, half + (9f / PlainBall), ink, unit);
                }
            }
        }
    }

    private void Rung(Vector2 centre, float radius, float aboveDeg, float half, Color ink, float width)
    {
        float below = (Mathf.RadToDeg(Attitude.PitchRad) - aboveDeg) / DegreesShown;
        float reach = Mathf.Min(half, Mathf.Sqrt(Mathf.Max(0f, 1f - (below * below))));
        if (reach > 0f)
        {
            DrawLine(centre + (BallPoint(-reach, aboveDeg, Attitude) * radius),
                centre + (BallPoint(reach, aboveDeg, Attitude) * radius), ink, width, antialiased: true);
        }
    }

    private void RungNumber(Vector2 centre, float radius, float aboveDeg, float along, Color ink, float unit)
    {
        const float Room = 0.9f; // a number nearer the rim than this is left off whole
        string text = Mathf.RoundToInt(Mathf.Abs(aboveDeg)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var drop = new Vector2(0f, 4f * unit).Rotated(Attitude.RollRad); // from the line's height to the baseline
        for (int side = -1; side <= 1; side += 2)
        {
            var at = BallPoint(side * along, aboveDeg, Attitude);
            if (at.Length() < Room)
            {
                _ink.Centred(this, text, centre + (at * radius) + drop, LadderTextSize * unit, ink, turn: Attitude.RollRad);
            }
        }
    }

    private void DrawBankPointer(Vector2 centre, float ball, float unit)
    {
        var up = Vector2.Up.Rotated(Attitude.RollRad);
        var side = up.Orthogonal() * 6f * unit;
        var foot = centre + (up * (ball - (20f * unit)));
        InstrumentInk.Outlined(this, Pointer, 0.7f * unit, centre + (up * (ball - (10f * unit))), foot + side, foot - side);
    }

    private void DrawRing(Vector2 centre, float unit)
    {
        const float Middle = (RingBall + RingRadius - 8f) / 2f; // the band between the ball and the bezel's lip
        for (int mark = 0; mark < 360; mark += 10)
        {
            float turn = RingTurn(mark, HeadingDeg);
            var outward = Vector2.Up.Rotated(turn);
            if (mark % 90 == 0)
            {
                _ink.Centred(this, Cardinals[mark / 90], centre + (outward * (Middle - 7f) * unit), LetterSize * unit, Cream, turn: turn);
            }
            else if (mark % 30 == 0)
            {
                _ink.Centred(this, (mark / 10).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    centre + (outward * (Middle - 5f) * unit), RingNumberSize * unit, Cream, turn: turn);
            }
            else
            {
                DrawLine(centre + (outward * (RingBall + 5f) * unit), centre + (outward * (RingBall + 12f) * unit),
                    Cream, 1.6f * unit, antialiased: true);
            }
        }

        if (Target is { } target)
        {
            InstrumentInk.Diamond(this, target.Ink, unit,
                centre + (Vector2.Up.Rotated(RingTurn(target.Deg, HeadingDeg)) * Middle * unit), 8f);
        }

        var top = centre - new Vector2(0f, RingRadius * unit);
        InstrumentInk.Outlined(this, Pointer, 0.7f * unit, top + (new Vector2(0f, 11f) * unit),
            top + (new Vector2(-7f, -2f) * unit), top + (new Vector2(7f, -2f) * unit));
    }
}
