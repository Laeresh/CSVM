using Godot;

namespace CSVM.Display;

/// <summary>The SubViewport of the cockpit-locked HUD panel (<c>Flight.Hud.XrHudPanel</c>). A
/// distinct type, so <see cref="HudMetrics"/> can tell a HUD drawn on the panel from one drawn on a
/// screen.</summary>
public sealed partial class HudPanelSurface : SubViewport
{
}
