namespace CSVM.Flight.Airframe;

/// <summary>What one round spent on an aircraft, for what follows it: the kill, the event, the pilot's line and the
/// AI's steady-hand roll.</summary>
/// <param name="Part">The struck zone, or the mapped data part where the ledger tracks no such zone.</param>
/// <param name="State">The struck zone's state after the spend, null for a spend no zone took.</param>
/// <param name="ArmorBefore">The whole aircraft's armor as the round arrived.</param>
/// <param name="HealthBefore">The whole aircraft's health as the round arrived.</param>
/// <param name="Destroyed">Whether the round exhausted the aircraft's health.</param>
public readonly record struct SpentHit(
    string Part, PlaneDamage.PartState? State, float ArmorBefore, float HealthBefore, bool Destroyed);
