using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>An aircraft as the weapons see it: what rounds, gunners, scans and target markers read off it and do to it.
/// <c>Rigs.FlightController</c> is the one implementation. A scan holds an aircraft as
/// its candidate's source, so two references to one aircraft are always the same object.</summary>
public interface ICombatAircraft : IBeeperSubject
{
    /// <summary>The aircraft's scene node. It stays answerable after the node is freed, for the validity test.</summary>
    Node3D Node { get; }

    /// <summary>The physics body rounds strike, or null for an aircraft with no collision hull.</summary>
    IAircraftBody? Body { get; }

    /// <summary>The weapons it carries.</summary>
    AircraftWeapons Weapons { get; }

    /// <summary>The identity of the rounds it fires.</summary>
    int PlayerIndex { get; }

    /// <summary>The flight model's velocity, m/s.</summary>
    Vector3 WorldVelocity { get; }

    /// <summary>The unit vector out of the nose.</summary>
    Vector3 NoseDirection { get; }

    /// <summary>The flight model's attitude.</summary>
    Basis Attitude { get; }

    /// <summary>Whether a person flies it.</summary>
    bool IsHumanPiloted { get; }

    /// <summary>Whether another machine owns it.</summary>
    bool RemoteOwned { get; }

    /// <summary>Whether a round can hit it: in play and not racing.</summary>
    bool Shootable { get; }

    /// <summary>Whether it flies a race.</summary>
    bool Racing { get; }

    /// <summary>Whether its AI pilot escorts another aircraft.</summary>
    bool IsWingman { get; }

    /// <summary>What its pilot gives it beyond the airframe's own values.</summary>
    PilotBonus Bonus { get; }

    /// <summary>The airframe's own <c>target_bias</c>, 0 without stats.</summary>
    float TargetBias { get; }

    /// <summary>What its pilot has selected or its AI gunner holds.</summary>
    object? HeldTarget { get; }

    /// <summary>The node name, what a selection is matched and logged by.</summary>
    string NodeName { get; }

    /// <summary>What is left of the whole hull's health, 0 to 1, or null without a damage model.</summary>
    float? HealthShare { get; }

    /// <summary>What is left of the whole hull's armor, 0 to 1, or null without a damage model.</summary>
    float? ArmorShare { get; }

    /// <summary>The mission's objective marker on it.</summary>
    ObjectiveMark Objective { get; }

    /// <summary>The name line its marker prints for a pane on <paramref name="ownTeam"/>. A mode's tag (a flag
    /// carrier's) wins while it stands, read by that pane's side. Under it a network seat reads by its callsign. Under
    /// that is the airframe's common name, never <see cref="NodeName"/>. Null with no airframe bound.</summary>
    string? DisplayNameFor(int ownTeam);

    /// <summary>Stuns its AI pilot for <paramref name="seconds"/>. False when nobody took the stun.</summary>
    bool TryStunPilot(float seconds);

    /// <summary>Chokes its engine for <paramref name="seconds"/>. False when the engine took no choke.</summary>
    bool TryChokeEngine(float seconds);

    /// <summary>Tells its listeners that a round left one of its carried guns.</summary>
    void ReportWeaponFired(WeaponDef weapon, Vector3 origin, Vector3 direction);
}
