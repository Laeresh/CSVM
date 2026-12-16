using Godot;

namespace CSVM.Flight.Ai;

/// <summary>What one pursuit step asks of <see cref="AiControlLaw"/> (<see cref="AiPilot.OrderFor"/>).
/// <c>GunLead</c> has the law solve a firing solution on the aim point. <c>BreaksOff</c> marks the
/// decoded break-off, which flies the cruise table.</summary>
public readonly record struct PursuitOrder(Vector3 Aim, Vector3 AimVelocity, bool GunLead, bool BreaksOff);
