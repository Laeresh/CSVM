using System.Linq;
using CSVM.Display;
using CSVM.Flight.Hud;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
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
        var hud = new FlightHud().AttachBare(canvas);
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

    [Suite("own-instruments-cockpit",
        "every stock plane's cockpit carries CSVM's compass and horizon on the original's own nodes: New "
        + "shows ours alone and Original the game's alone, live; the card turns against the aircraft's yaw "
        + "and its front reads the heading the tape reads; the ball takes the original ball's attitude and "
        + "the bank pointer the roll alone")]
    internal static void OwnInstrumentsCockpit(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        var texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        ctx.RequirePlane("pfhorizon");
        var context = new SettingContext(Det: true, Enhanced: false, Panes: 1);
        using var textures = new TextureArchive(texturesPath);
        var cluster = new GaugeCluster
        {
            HeadingDeg = 50f,
            HorizonPitchRad = Mathf.DegToRad(12f),
            HorizonRollRad = Mathf.DegToRad(-25f),
        };
        int built = 0;
        try
        {
            foreach (string plane in AirframeRegistry.Stock.Select(a => a.Node))
            {
                var builder = new PlaneBuilder(ctx.Planes, textures, cockpitInterior: true);
                var model = builder.Build(plane);
                if (builder.CockpitInterior == null)
                    continue;
                built++;
                try
                {
                    Cockpit(ctx, plane, builder, cluster, context);
                }
                finally
                {
                    model?.Free();
                }
            }
            ctx.Check(ctx.SyntheticData ? built > 0 : built == AirframeRegistry.Stock.Count, $"{built} cockpits were built");
        }
        finally
        {
            InstrumentsSetting.Lookup.ResolveFrom(null, null, context);
            cluster.Free();
        }
    }

    private static void Cockpit(TestContext ctx, string plane, PlaneBuilder builder, GaugeCluster cluster, SettingContext context)
    {
        var interior = builder.CockpitInterior!;
        Node3D? Node(string name) => WorldAndToolSuites.FindNamed(interior, name);
        var (compass, horizon, card) = (Node(CockpitInstruments.CompassName), Node(CockpitInstruments.HorizonName), Node("card"));
        ctx.Check(compass != null && horizon != null && card != null, $"{plane}: both instruments are mounted");
        if (compass == null || horizon == null || card == null || CockpitGauges.Bind(builder) is not { } panel)
            return;
        foreach (string word in new[] { InstrumentsSetting.New, InstrumentsSetting.Original, InstrumentsSetting.New })
        {
            InstrumentsSetting.Lookup.ResolveFrom(word, null, context);
            panel.Apply(cluster);
            bool own = word == InstrumentsSetting.New;
            bool Shown(string name) => Seen(Node(name)!, interior);
            ctx.Check(compass.Visible == own && horizon.Visible == own && Shown("compass") != own && Shown("g730") != own && Shown("pfhorizon") != own,
                $"{plane}, {word}: own {compass.Visible}/{horizon.Visible}, original drum {Shown("compass")}, window {Shown("g730")}, ball {Shown("pfhorizon")}");
        }

        var copy = SceneCopy.Of(interior);
        CockpitInstruments.TakeOut(copy);
        ctx.Check(WorldAndToolSuites.FindNamed(copy, CockpitInstruments.CompassName) == null && Seen(WorldAndToolSuites.FindNamed(copy, "g730")!, copy),
            $"{plane}: an export taken with ours shown holds the original's instruments");
        copy.Free();

        // The card's sheet runs north to north with the heading rising leftward, so its front's u is the reading.
        var arrays = ((MeshInstance3D)card).Mesh.SurfaceGetArrays(0);
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        int front = Enumerable.Range(0, points.Length).MaxBy(i => (card.Transform.Basis * points[i]).Z);
        float reads = (1f - uvs[front].X) * 360f;
        ctx.Check(Mathf.Abs(Mathf.Wrap(reads - cluster.HeadingDeg, -180f, 180f)) < 3f,
            $"{plane}: the card's front reads {reads:0.0} at heading {cluster.HeadingDeg:0}");
        ctx.Check(Node("ball")!.Transform.Basis.Orthonormalized().IsEqualApprox(Node("pfhorizon")!.Transform.Basis.Orthonormalized()),
            $"{plane}: the ball stands at the original ball's attitude");
        ctx.Check(Node("pointer")!.Transform.Basis.IsEqualApprox(new Basis(Vector3.Back, -cluster.HorizonRollRad)),
            $"{plane}: the bank pointer takes the roll alone");
    }

    private static bool Seen(Node3D node, Node3D root)
    {
        for (Node? at = node; at != root && at != null; at = at.GetParent())
        {
            if (at is Node3D { Visible: false })
                return false;
        }
        return true;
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
