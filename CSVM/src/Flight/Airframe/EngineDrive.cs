using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>Everything the engine slot's curves read this frame. The original's per-frame routine
/// takes the throttle lever plus two things off the airframe's own state. This carries all three, so
/// no audio path derives them again.</summary>
/// <param name="Throttle">The lever, [0..1], which the curves' own control points are in terms of.</param>
/// <param name="TurnRate">rad/s about everything EXCEPT the nose axis.</param>
/// <param name="ClimbAttitude">The original's <c>a</c>: negative climbing, positive diving.</param>
/// <param name="Boosting">The nitro boost flag (<see cref="FlightModel.Boosting"/>).</param>
public readonly record struct EngineDrive(
    float Throttle, float TurnRate, float ClimbAttitude, bool Boosting = false)
{
    /// <summary>The two quantities the engine slot reads off the airframe, in the original's own
    /// terms. Written once here because both turn on the frame convention. Ours is nose −Z where the
    /// original's row 2 is −nose, so the climb term needs no negation and looks wrong.</summary>
    internal static EngineDrive From(FlightModel model, bool boosting = false) => new(
        model.Throttle,
        // ⚠ Pitch and yaw ONLY. The original squares the two orientation rows perpendicular to the
        // nose and drops the nose-axis one. A roll does not raise the note however fast it goes.
        Mathf.Sqrt((model.BodyRates.X * model.BodyRates.X) + (model.BodyRates.Y * model.BodyRates.Y)),
        // The original reads orientation row 2's Y, and row 2 is −nose; our nose is −Attitude.Z, so
        // its `a` IS Attitude.Z.Y with no sign flip. Negative climbing, as its own decode says.
        model.Attitude.Z.Y,
        boosting);
}
