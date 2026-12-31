using System;
using System.Collections.Generic;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Roster;

/// <summary>A race's start: every pilot respawns on the one spawn player 1 takes, at the same
/// heading, throttle and speed. The opening instead puts each seat at its own place on the
/// <see cref="StartCircle"/> about that spawn, so the field is apart at GO. Anchor selection
/// stays with <see cref="SpawnPicker"/>, which keeps the mission list, <c>PLAYER_INIT</c> and
/// <c>--pos</c>. Pilots in a race do not collide, so sharing the respawn point is safe.
/// ⚠ Not built under <c>--det</c>: the caller picks the plain <see cref="SpawnPicker"/> there, so
/// a scripted run stays byte-identical. Never add a bypass branch inside this class.</summary>
public sealed class SharedSpawnStarts : IFlightStarts
{
    private readonly SpawnPicker _picker;
    private readonly Func<Vector3, float?>? _groundAt;

    /// <param name="picker">Resolves the one spawn; this class reimplements no part of it.</param>
    /// <param name="groundAt">The ground's height under a point, which lifts the start circle clear.</param>
    public SharedSpawnStarts(SpawnPicker picker, Func<Vector3, float?>? groundAt = null)
    {
        _picker = picker;
        _groundAt = groundAt;
    }

    public IReadOnlyList<FlightStart> ChooseStarts(IReadOnlyList<SpawnPoint>? spawns,
        ZrdrSet missionZrdr, int spawnBase, int playerCount)
    {
        var (pos, lookAt) = _picker.ChooseSpawn(spawns, missionZrdr, spawnBase, 0, "race start ");
        var (throttle, speed) = _picker.StartState(spawns, missionZrdr);
        var start = new FlightStart(pos, lookAt, throttle, speed);
        var circle = StartCircle.Places(pos, lookAt, playerCount, _groundAt);
        var starts = new FlightStart[playerCount];
        for (int i = 0; i < playerCount; i++)
            starts[i] = start with { Opening = circle[i] };
        Log.Info("flight", $"spawn [race] all {playerCount} pilots respawn on the one point, the opening spread round the start circle ({pos.X:0},{pos.Y:0},{pos.Z:0})");
        return starts;
    }
}
