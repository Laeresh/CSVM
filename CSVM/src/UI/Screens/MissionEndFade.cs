using System;
using CSVM.Display;
using CSVM.Session.Campaign;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using Godot;

namespace CSVM.UI.Screens;

/// <summary>
/// The mission-end black-out: a full-screen <see cref="ColorRect"/> that reads
/// <see cref="CampaignDirector.LeavingFade"/> every frame and paints it straight onto the alpha
/// channel. The original's ending path (<c>FUN_00443090</c>) ramps black over a copied frame for
/// the leaving hold's two seconds (docs/formats/objectives.md, "The mission-end path"). This polls the director's own clock instead, so the ramp is exactly the hold's and the
/// next screen always takes over on black. A career sortie's fly-out fades through the same overlay
/// (<see cref="CareerDirector.LeavingFade"/>). Self-mounting, one per rig's <c>HudParent</c>, the
/// same shape <see cref="Overlays.ObjectivesHud"/> uses for a per-pane readout.
/// </summary>
public sealed partial class MissionEndFade : Node
{
    private readonly Func<float> _fade;
    private CanvasLayer? _hudLayer;
    private ColorRect? _rect;

    private MissionEndFade(Func<float> fade)
    {
        Name = "mission_end_fade";
        _fade = fade;
    }

    /// <summary>Builds the overlay over a campaign director. Hidden until the director's fade
    /// leaves 0, so a session that never ends the mission renders exactly what it rendered
    /// before this existed.</summary>
    public static MissionEndFade Build(CampaignDirector director) => new(() => director.LeavingFade);

    /// <summary>Builds the overlay over a career sortie's fly-out, hidden until its fade begins.</summary>
    public static MissionEndFade Build(CareerDirector director) => new(() => director.LeavingFade);

    public override void _Ready()
    {
        _hudLayer = new CanvasLayer { Layer = HudLayers.MissionEndFade, Name = "mission_end_fade_layer", Visible = false };
        _rect = new ColorRect
        {
            Color = new Color(0f, 0f, 0f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _hudLayer.AddChild(_rect);
        AddChild(_hudLayer);
    }

    public override void _Process(double delta) => Refresh(_fade());

    /// <summary>Paints one alpha onto the overlay, exposed so a suite can assert the drawn state
    /// directly off a director's own <see cref="CampaignDirector.LeavingFade"/> without a frame of
    /// <c>_Process</c> in between.</summary>
    public void Refresh(float alpha)
    {
        if (_rect == null || _hudLayer == null)
        {
            return;
        }

        _rect.Color = new Color(0f, 0f, 0f, alpha);
        _hudLayer.Visible = alpha > 0f;
    }
}
