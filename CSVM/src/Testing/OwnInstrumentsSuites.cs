using CSVM.Flight.Hud;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>CSVM's own heading tape and horizon gauge on a live pane, under every word of the two
/// options that choose them. Where a mark stands is <c>CSVM.Tests</c>' <c>OwnInstrumentsTests</c>.</summary>
internal static class OwnInstrumentsSuites
{
    [Suite("own-instruments",
        "the Instruments and Horizon Gauge options on a live pane: New shows CSVM's tape and Original the "
        + "game's, never both; the gauge shows under Horizon and Horizon + Compass and not under Off; the "
        + "ring hides either tape; Minimal, the cockpit view and a cutscene take tape and gauge off; the "
        + "layout editor shows both whatever the words say; the gauge stands inside the pane with its "
        + "bottom edge where the layout puts it in both sizes; and their pictures rasterise")]
    internal static void OwnInstruments(TestContext ctx)
    {
        var context = new SettingContext(Det: true, Enhanced: false, Panes: 1);
        var canvas = new CanvasLayer();
        ctx.Host.AddChild(canvas);
        var hud = HudLayoutSuites.AttachBare(new FlightHud(), canvas);
        try
        {
            ctx.Check(hud.Tape != null && hud.Horizon != null, $"the tape and the gauge build from the shipped art");
            foreach (string name in new[] { "heading_tape", "horizon_bezel", "horizon_glass" })
            {
                ctx.Check(HudSvg.Load(name)?.At(1.5f) is { } picture && picture.GetWidth() > 100, $"{name} rasterises");
            }

            foreach (string instruments in InstrumentsSetting.Words)
            {
                foreach (string gauge in HorizonGaugeSetting.Words)
                {
                    InstrumentsSetting.Lookup.ResolveFrom(instruments, null, context);
                    HorizonGaugeSetting.Lookup.ResolveFrom(gauge, null, context);
                    Words(ctx, hud, $"{instruments}, {gauge}", instruments == InstrumentsSetting.New, gauge);
                }
            }
        }
        finally
        {
            InstrumentsSetting.Lookup.ResolveFrom(null, null, context);
            HorizonGaugeSetting.Lookup.ResolveFrom(null, null, context);
            canvas.Free();
        }
    }

    private static void Words(TestContext ctx, FlightHud hud, string words, bool own, string gauge)
    {
        bool ring = gauge == HorizonGaugeSetting.HorizonCompass, shown = gauge != HorizonGaugeSetting.Off;
        hud.FollowInstruments();
        Reads(ctx, hud, words, !ring && !own, !ring && own, shown);

        hud.SetHudMode(HudMode.Minimal);
        Reads(ctx, hud, $"{words}, Minimal", false, false, false);
        hud.SetHudMode(HudMode.Full);
        hud.SetCockpitView(true);
        Reads(ctx, hud, $"{words}, cockpit", false, false, false);
        hud.SetCockpitView(false);
        hud.SetVisible(false);
        Reads(ctx, hud, $"{words}, cutscene", false, false, false);
        hud.SetVisible(true);

        var editor = new Control();
        hud.OpenLayoutEditor(editor);
        Reads(ctx, hud, $"{words}, layout editor", !own, own, true);
        hud.CloseLayoutEditor(editor);
        editor.Free();

        hud.Horizon!._Process(0.0);
        float pane = hud.Horizon.GetViewportRect().Size.Y;
        float scale = HudMetrics.Scale(hud.Horizon);
        ctx.Check(Mathf.IsEqualApprox(hud.Horizon.Size.X, 2f * HorizonGauge.RefRadius * scale)
            && Mathf.Abs(hud.Horizon.Position.Y + hud.Horizon.Size.Y - (pane + (HudLayout.GaugePlace.Dy * scale))) < 0.01f,
            $"{words}: the gauge, {hud.Horizon.Size.X:0.0} px wide, ends at {hud.Horizon.Position.Y + hud.Horizon.Size.Y:0.0} of {pane:0}");
    }

    private static void Reads(TestContext ctx, FlightHud hud, string when, bool original, bool own, bool gauge) =>
        ctx.Check(hud.Compass!.Visible == original && hud.Tape!.Visible == own && hud.Horizon!.Visible == gauge,
            $"{when}: original tape {hud.Compass.Visible}, own tape {hud.Tape!.Visible}, gauge {hud.Horizon!.Visible}");
}
