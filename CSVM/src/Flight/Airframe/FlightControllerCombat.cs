using CSVM.Flight.Weapons;
using Godot;

namespace CSVM.Flight.Airframe;

// The aircraft as the weapons see it. The members it already carries by these names satisfy the contract unwritten.
public partial class FlightController : ICombatAircraft
{
    Node3D ICombatAircraft.Node => this;

    IAircraftBody? ICombatAircraft.Body => Body;

    bool ICombatAircraft.Racing => Modes.Racing;

    bool ICombatAircraft.IsWingman => Pilot?.Escort != null;

    float ICombatAircraft.TargetBias => Stats?.AiTargetBias ?? 0f;

    float? ICombatAircraft.HealthShare => Damage is { } d ? TargetRef.Fraction(d.WholeHealth, d.WholeHealthMax) : null;

    float? ICombatAircraft.ArmorShare => Damage is { } d ? TargetRef.Fraction(d.WholeArmor, d.WholeArmorMax) : null;

    /// <inheritdoc/>
    public string? DisplayNameFor(int ownTeam) =>
        MarkerName?.Invoke(ownTeam) ?? PilotName ?? (Stats is { } stats ? PlaneRoster.PlaneDisplayName(stats) : null);
}
