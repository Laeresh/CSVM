using CSVM.Flight.Ai;
using CSVM.Flight.Weapons;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>An aircraft as <see cref="TargetHud"/> reads it, the pane's own and the ones it marks.
/// <c>Rigs.FlightController</c> is the one implementation.</summary>
public interface IMarkedAircraft : IPilotedAircraft
{
    /// <summary>What its pilot has selected, and the selection's feeds.</summary>
    SeatTargeting Targeting { get; }

    /// <summary>The name its seat gives the pilot, or null.</summary>
    string? PilotName { get; }

    /// <summary>Whether the selected gun group reaches a target at <paramref name="targetPos"/>.
    /// <paramref name="margin"/> widens the range for a bracket that is on already.</summary>
    bool GunReachesTarget(Vector3 targetPos, Vector3 targetVel, float margin = 0f);

    /// <summary>Where to aim the selected gun group at that target, or null with no shot to show.</summary>
    Vector3? LeadPointFor(Vector3 targetPos, Vector3 targetVel);
}
