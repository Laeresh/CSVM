using System;
using CSVM.Flight.Weapons;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>An aircraft as the types from the airframe up read it: what it is built of and what state it is in. What
/// the weapons ask is <see cref="ICombatAircraft"/>. <c>Rigs.FlightController</c> is the one implementation.</summary>
public interface IFlownAircraft : ICombatAircraft
{
    /// <summary>The airframe's stats, or null on a bare rig.</summary>
    PlaneStats? Stats { get; }

    /// <summary>The drawn model, or null before one is bound.</summary>
    Node3D? PlaneModel { get; }

    /// <summary>What it shows and sounds like beyond its model.</summary>
    AircraftPresentation Presentation { get; }

    /// <summary>The half box its bounding sphere is judged on, zero for an aircraft never judged by one.</summary>
    Vector3 SphereHalfBox { get; }

    /// <summary>Whether it is down, as a wreck or gone.</summary>
    bool Crashed { get; }

    /// <summary>Whether its hull is spent, from the kill through the fall until it respawns.</summary>
    bool Destroyed { get; }

    /// <summary>Set, every strike is offered here first, and a true answer spends nothing on this machine.</summary>
    Func<AircraftHit, bool>? HitRouter { get; }

    /// <summary>Spends one round on the hull named <paramref name="colliderPart"/>, struck at <paramref name="impact"/>.
    /// <paramref name="damageScale"/> is a blast's falloff share, 1 for a direct round.</summary>
    void TakeProjectileHit(WeaponDef weapon, Vector3 impact, string colliderPart, int shooter, float damageScale = 1f);
}
