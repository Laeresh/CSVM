using CSVM.Flight.Weapons;
using CSVM.Mech3;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>What the rounds of one step are aimed by, as the aircraft has it that step.</summary>
/// <param name="Model">The flight model the rounds leave from.</param>
/// <param name="Gunner">The AI gunner whose lead the rounds take, null without one.</param>
/// <param name="MountAim">The AI rocketeer's clamped aim in world space, null without one.</param>
/// <param name="SurfaceVehicles">The surface vehicles a person's guns may snap onto.</param>
/// <param name="Structures">The structures a person's guns may snap onto.</param>
public readonly record struct FiringContext(
    FlightModel Model, IGunnerAim? Gunner, Vector3? MountAim,
    ISurfaceVehicles? SurfaceVehicles, DestructibleRegistry? Structures);
