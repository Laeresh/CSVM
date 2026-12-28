using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;

namespace CSVM.Flight.Ai;

/// <summary>Which other aircraft a pilot is about to collide with, over <see cref="AiPilot.ConflictDepth"/>. A
/// remake-only rule (docs/org/aiPilot.md).</summary>
internal static class ConflictScan
{
    /// <summary>The aircraft <paramref name="self"/> is on the deepest predicted conflict with, or null for none. Skips
    /// <paramref name="except"/>, a pursuer's own quarry, and a racing aircraft, which nothing collides with.
    /// ⚠ Do not drop the same-net skip: aircraft walking one net fly it as a formation, inside the
    /// bubble, and the rule scatters them (docs/org/aiPilot.md).</summary>
    public static FlightController? Deepest(IReadOnlyList<IAircraftBody> aircraft, FlightController self, object? except)
    {
        FlightController? deepest = null;
        float worst = 0f;
        var pos = self.WorldPosition;
        var velocity = self.WorldVelocity;
        int? net = self.Pilot?.Patrol?.Net.Id;
        for (int i = 0; i < aircraft.Count; i++)
        {
            if (aircraft[i].Rig is not FlightController rig || ReferenceEquals(rig, self) || ReferenceEquals(rig, except)
                || !rig.Shootable)
            {
                continue;
            }
            if (net != null && rig.Pilot?.Patrol?.Net.Id == net)
                continue;
            var toOther = rig.WorldPosition - pos;
            if (toOther.LengthSquared() > AiPilot.AvoidReachM * AiPilot.AvoidReachM)
                continue;
            float depth = AiPilot.ConflictDepth(toOther, rig.WorldVelocity - velocity, out _);
            if (depth > worst)
            {
                worst = depth;
                deepest = rig;
            }
        }

        return deepest;
    }
}
