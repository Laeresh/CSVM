using CSVM.Flight.Airframe;

namespace CSVM.Flight.Rigs;

/// <summary>Reads <see cref="FlightController.Pilot"/>'s AI decision for this frame.</summary>
public sealed class PilotInputSource : IFlightInputSource
{
    private readonly FlightController _owner;

    public PilotInputSource(FlightController owner) => _owner = owner;

    public FlightInput Read(float dt) => _owner.NextPilotInput(dt);
}

/// <summary>Reads this pane's keyboard and gamepad.</summary>
public sealed class KeyboardInputSource : IFlightInputSource
{
    private readonly FlightController _owner;

    public KeyboardInputSource(FlightController owner) => _owner = owner;

    public FlightInput Read(float dt) => _owner.ReadKeyboard(dt);
}
