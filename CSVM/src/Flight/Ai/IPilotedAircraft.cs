using CSVM.Flight.Airframe;

namespace CSVM.Flight.Ai;

/// <summary>An aircraft as another aircraft's AI pilot reads it: the pilot at its stick beside what the airframe
/// tells. <c>Rigs.FlightController</c> is the one implementation.</summary>
public interface IPilotedAircraft : IFlownAircraft
{
    /// <summary>Its AI pilot, or null for one a person or another machine flies.</summary>
    AiPilot? Pilot { get; }

    /// <summary>The claim for the one attacker that may break off in front of it this step.</summary>
    BreakOffTurn BreakOffTurn { get; }

    /// <summary>Whether it is pinned in place: parked, or rolling on a path.</summary>
    bool Held { get; }
}
