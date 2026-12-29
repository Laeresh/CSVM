using Godot;

namespace CSVM.Flight.Hud;

/// <summary>A seat as <see cref="HudLayoutEditor"/> takes it: the HUD it lays out, the pads that drive it and the
/// keys it holds meanwhile. <c>Rigs.FlightController</c> is the one implementation.</summary>
public interface IHudEditorSeat
{
    /// <summary>The seat's scene node, for the validity test.</summary>
    Node3D Node { get; }

    /// <summary>What the seat's pane draws for its pilot.</summary>
    FlightHud PilotHud { get; }

    /// <summary>Whether a headset flies the seat.</summary>
    bool InHeadset { get; }

    /// <summary>Which of this machine's players flies the seat.</summary>
    int LocalPlayer { get; }

    /// <summary>The pads that fly the seat, or null for every connected one.</summary>
    int[]? PadDevices { get; }

    /// <summary>Holds the seat's controls while the editor is up.</summary>
    void BeginHudEditor();

    /// <summary>Gives the seat's controls back.</summary>
    void EndHudEditor();
}
