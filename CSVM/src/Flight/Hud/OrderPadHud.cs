using CSVM.Bindings;
using CSVM.Display;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>The captain's order d-pad in a career sortie: a cross in the lower left with an order at
/// each arm. The arms follow the pad bindings: ATTACK up, COVER down, ROCKETS left, ENGAGE right. It stands
/// right of the left dial column, low in the pane, so it never covers a dial. What it shows is
/// <see cref="Pad"/>'s; this owns only the look, in the message stack's font, size and colours.
/// Built on the HUD layer by <see cref="FlightHud.AttachOrderPad"/>.</summary>
public sealed partial class OrderPadHud : Control
{
    // The glyph's centre in the 1440p reference, right of the left dial column (x 340-511 from its
    // anchor). Its height is level with the altimeter's lower half, measured from the bottom.
    private const float RefCentreX = 800f;
    private const float RefCentreY = 1180f;
    private const float RefArm = 54f;      // centre to an arm's tip
    private const float RefArmHalf = 20f;  // half an arm's width
    private const float RefLabelGap = 12f;
    private const float RefGlow = 2.5f;    // how far the glow's copies sit from the label
    private const int RefFontSize = 30;    // the message stack's own size

    private static readonly Color CrossFill = new(0f, 0f, 0f, 0.45f);
    private static readonly Color IdleLabel = new(0.9f, 0.9f, 0.9f, 0.7f);
    private static readonly Color StandingLabel = new(1f, 1f, 1f);
    private static readonly Color StandingGlow = new(MarkerDraw.HudBlue, 0.4f);
    private static readonly Color ArmLit = new(MarkerDraw.HudBlue, 0.55f);
    private static readonly Color ArmPressed = new(MarkerDraw.HudBlue.Lightened(0.5f), 0.9f);

    // The auto-dock prompt's pale yellow, the HUD's colour for a line that wants the eye now.
    private static readonly Color FlashLabel = new(1f, 1f, 64f / 255f);
    private static readonly Color FlashGlow = new(1f, 1f, 64f / 255f, 0.45f);

    private static readonly Vector2[] GlowOffsets =
    {
        new(1f, 0f), new(-1f, 0f), new(0f, 1f), new(0f, -1f),
        new(0.7f, 0.7f), new(-0.7f, 0.7f), new(0.7f, -0.7f), new(-0.7f, -0.7f),
    };

    // The order each arm carries, matching the d-pad bindings, and the label it reads.
    private static readonly (FlightOrder Order, string Line, Vector2 Arm)[] Arms =
    {
        (FlightOrder.AttackMyTarget, "hud.order_attack", Vector2.Up),
        (FlightOrder.CoverMe, "hud.order_cover", Vector2.Down),
        (FlightOrder.UseRockets, "hud.order_rockets", Vector2.Left),
        (FlightOrder.EngageAtWill, "hud.order_engage", Vector2.Right),
    };

    private bool _drawn;

    /// <summary>The state drawn: up or not, and each label's glow and flash.</summary>
    public OrderPad Pad { get; } = new();

    /// <summary>The glyph's centre in a reading box at HUD scale <paramref name="scale"/>. It is
    /// measured from the left dial column's anchor and the box's bottom, as the dials are.</summary>
    public static Vector2 Centre(Rect2 box, float scale) =>
        new(GaugeCluster.ColumnAnchors(box, scale).Left + (RefCentreX * scale), GaugeCluster.FromBottom(RefCentreY, scale, box.End.Y));

    public override void _Process(double delta)
    {
        // Track the pane, the per-frame resize every pane HUD does.
        Position = Vector2.Zero;
        Size = GetViewportRect().Size;
        if (Pad.Visible || _drawn)
        {
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        float s = Size.Y <= 0f ? 0f : HudMetrics.Scale(this);
        _drawn = Pad.Visible && s > 0f;
        if (!_drawn)
        {
            return;
        }

        var c = Centre(HudMetrics.ReadingBox(this), s);
        float arm = RefArm * s, half = RefArmHalf * s;
        var vertical = new Rect2(c.X - half, c.Y - arm, 2f * half, 2f * arm);
        var horizontal = new Rect2(c.X - arm, c.Y - half, 2f * arm, 2f * half);
        var shadow = Vector2.One * 2f * s;
        DrawRect(new Rect2(vertical.Position + shadow, vertical.Size), MarkerDraw.Shadow);
        DrawRect(new Rect2(horizontal.Position + shadow, horizontal.Size), MarkerDraw.Shadow);
        DrawRect(vertical, CrossFill);
        DrawRect(horizontal, CrossFill);

        var font = GetThemeDefaultFont();
        int fontSize = Mathf.Max(1, Mathf.RoundToInt(RefFontSize * s * HudMetrics.StatusTextScale));
        foreach (var (order, line, dir) in Arms)
        {
            string label = Lines.Text(line);
            // The arm past the centre square, lit while its order stands and brighter while pressed.
            var tip = c + (dir * arm);
            var extent = (dir.Abs() * (arm - half)) + (new Vector2(dir.Y, dir.X).Abs() * 2f * half);
            if (Pad.Pressed == order || Pad.Glows(order) || Pad.FlashLit(order))
            {
                DrawRect(new Rect2(c + (dir * (arm + half) / 2f) - (extent / 2f), extent), Pad.Pressed == order ? ArmPressed : ArmLit);
            }

            DrawLabel(font, fontSize, s, label, LabelAt(font, fontSize, label, tip + (dir * RefLabelGap * s), dir), order);
        }

        DrawPolyline(Outline(c, arm, half), MarkerDraw.HudBlue, Mathf.Max(1f, 2f * s));
    }

    // The twelve corners of the cross, closed.
    private static Vector2[] Outline(Vector2 c, float arm, float half) => new[]
    {
        c + new Vector2(-half, -arm), c + new Vector2(half, -arm), c + new Vector2(half, -half),
        c + new Vector2(arm, -half), c + new Vector2(arm, half), c + new Vector2(half, half),
        c + new Vector2(half, arm), c + new Vector2(-half, arm), c + new Vector2(-half, half),
        c + new Vector2(-arm, half), c + new Vector2(-arm, -half), c + new Vector2(-half, -half),
        c + new Vector2(-half, -arm),
    };

    // The baseline-left point a label is drawn from, set off its arm's tip on the arm's own side.
    private static Vector2 LabelAt(Font font, int fontSize, string label, Vector2 from, Vector2 dir)
    {
        var size = font.GetStringSize(label, HorizontalAlignment.Left, -1f, fontSize);
        float ascent = font.GetAscent(fontSize);
        float descent = size.Y - ascent;
        return dir switch
        {
            { Y: < 0f } => new Vector2(from.X - (size.X / 2f), from.Y - descent),
            { Y: > 0f } => new Vector2(from.X - (size.X / 2f), from.Y + ascent),
            { X: < 0f } => new Vector2(from.X - size.X, from.Y + (ascent / 2f) - (descent / 2f)),
            _ => new Vector2(from.X, from.Y + (ascent / 2f) - (descent / 2f)),
        };
    }

    // A flashing label alternates lit yellow and idle; a standing one glows blue under white text.
    private void DrawLabel(Font font, int fontSize, float s, string label, Vector2 at, FlightOrder order)
    {
        bool flashing = Pad.Flashing(order);
        bool lit = Pad.FlashLit(order);
        Color text = flashing ? (lit ? FlashLabel : IdleLabel) : Pad.Glows(order) ? StandingLabel : IdleLabel;
        Color? glow = flashing ? (lit ? FlashGlow : null) : Pad.Glows(order) ? StandingGlow : null;
        if (glow is { } halo)
        {
            foreach (var offset in GlowOffsets)
            {
                MarkerDraw.Text(this, font, at + (offset * RefGlow * s), label, fontSize, halo);
            }
        }

        MarkerDraw.Text(this, font, at + Vector2.One, label, fontSize, MarkerDraw.Shadow);
        MarkerDraw.Text(this, font, at, label, fontSize, text);
    }
}
