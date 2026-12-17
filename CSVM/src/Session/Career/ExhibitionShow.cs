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
        return Zones.Where((_, k) => (rose & (1 << k)) != 0).ToList();
    }

    /// <summary>One step of <paramref name="gang"/>'s people over the gates; answers the zones it completed. A plane out of play
    /// loses its run, so a relaunch neither keeps half a zone nor crosses a gate on the jump.</summary>
    internal IReadOnlyList<StuntZone> Step(IEnumerable<FlightController> gang)
    {
        var people = gang.Where(p => p.InPlay && p.IsHumanPiloted).ToList();
        foreach (var gone in _runs.Keys.Except(people).ToList())
        {
            _runs.Remove(gone);
        }

        int flown = Flown;
        foreach (var plane in people)
        {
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
}
