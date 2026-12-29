using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Flight.Modes;

namespace CSVM.Session.Career;

/// <summary>An exhibition's danger zones, flown in any order by Instant Action's gate rule (<see cref="StuntMission"/>). One person
/// flies a whole zone, both its gates, and the gang shares the zones flown. A co-op guest's are its host's word.</summary>
internal sealed class ExhibitionShow
{
    private readonly StuntMission _zones;

    // Each person's own run, so two planes never share one zone's gates.
    private readonly Dictionary<FlightController, StuntMission> _runs = new();

    internal ExhibitionShow(StuntMission zones) => _zones = zones;

    internal IReadOnlyList<StuntZone> Zones => _zones.Zones;

    /// <summary>The zones flown, a bit each by place in <see cref="Zones"/>. No world ships more than 17.</summary>
    internal int Flown { get; private set; }

    internal int Count => System.Numerics.BitOperations.PopCount((uint)Flown);

    internal bool IsFlown(int zone) => (Flown & (1 << zone)) != 0;

    /// <summary>Takes the host's zones flown and answers those new to this machine.</summary>
    internal IReadOnlyList<StuntZone> Follow(int flown)
    {
        int rose = flown & ~Flown;
        Flown = flown;
        return rose == 0 ? Array.Empty<StuntZone>() : ZonesOf(rose);
    }

    /// <summary>One step of <paramref name="gang"/>'s people over the gates; answers the zones it completed. A plane out of play
    /// loses its run, so a relaunch neither keeps half a zone nor crosses a gate on the jump.</summary>
    internal IReadOnlyList<StuntZone> Step(IReadOnlyList<FlightController> gang)
    {
        // Removing a key while a dictionary is enumerated is allowed, and spares the step a copy of them.
        foreach (var plane in _runs.Keys)
        {
            if (!Flies(plane) || !Among(gang, plane))
            {
                _runs.Remove(plane);
            }
        }

        int flown = Flown;
        for (int i = 0; i < gang.Count; i++)
        {
            var plane = gang[i];
            if (!Flies(plane))
            {
                continue;
            }

            if (!_runs.TryGetValue(plane, out var run))
            {
                _runs[plane] = run = _zones.ForAnotherPlayer();
            }

            run.Update(plane.WorldPosition);
            for (int k = 0; k < run.Zones.Count; k++)
            {
                flown |= run.Zones[k].Completed ? 1 << k : 0;
            }
        }

        return Follow(flown);
    }

    private static bool Flies(FlightController plane) => plane.InPlay && plane.IsHumanPiloted;

    private static bool Among(IReadOnlyList<FlightController> gang, FlightController plane)
    {
        for (int i = 0; i < gang.Count; i++)
        {
            if (gang[i] == plane)
            {
                return true;
            }
        }

        return false;
    }

    // Apart from Follow, since a method whose lambda takes a local makes that lambda's object on every call.
    private List<StuntZone> ZonesOf(int bits) => Zones.Where((_, k) => (bits & (1 << k)) != 0).ToList();
}
