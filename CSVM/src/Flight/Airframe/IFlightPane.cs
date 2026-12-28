namespace CSVM.Flight.Airframe;

/// <summary>One player's pane as a pass over the aircraft reads it: whose aircraft it follows and
/// what it alone draws. <c>Camera.PlayerRig</c> is the implementation.</summary>
public interface IFlightPane
{
    /// <summary>The visual layer only this pane draws, or 0 outside splitscreen.</summary>
    uint VisualLayer { get; }

    /// <summary>The aircraft its pilot flies, once the session has built it.</summary>
    FlightController? Controller { get; }
}
