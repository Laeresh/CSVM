using CSVM.Flight.Weapons;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>An AI gunner as the aircraft that carries it fires its rounds: the trigger, and the direction of each
/// one.</summary>
public interface IGunnerAim
{
    /// <summary>Whether the gunner holds the trigger this step.</summary>
    bool WantsFire { get; }

    /// <summary>One round's launch direction from the muzzle at <paramref name="muzzlePos"/>.
    /// ⚠ Every call draws from the gunner's random numbers, so ask once per round.</summary>
    Vector3 ShotDirection(Vector3 muzzlePos, out JudgedRound? judged);
}
