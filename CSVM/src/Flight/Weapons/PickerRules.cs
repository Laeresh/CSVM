namespace CSVM.Flight.Weapons;

/// <summary>What the aeroplanes' target picker (<c>Ai.AiTargetRanking</c>) and a turret's
/// (<see cref="TurretController"/>) share.</summary>
public static class PickerRules
{
    /// <summary>The decoded weight scale: one weight unit is worth 1200 m of distance.</summary>
    public const float WeightScale = 1200f;

    /// <summary>Whether a picker ranks live enemy aircraft ahead of every turret and structure
    /// candidate, fighting a structure only when no aircraft is in reach. A remake-only rule over
    /// the decoded picker, which has no class priority. The flag <c>--ai-targeting=decoded</c> turns
    /// it off and leaves the biases alone, so the original's arithmetic can be flown against this
    /// one. It settles once per launch, which is why it is a static. A career ground defence's raider
    /// opts out per gunner (<c>AiGunner.StructuresWithAircraft</c>); every other picker reads it as set.</summary>
    public static bool AircraftFirst { get; set; } = true;
}
