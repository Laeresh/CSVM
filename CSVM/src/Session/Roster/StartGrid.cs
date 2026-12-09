using System;
using System.Collections.Generic;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Roster;

/// <summary>The abreast starting grid: one anchor spawn, every pilot fanned symmetrically about it
/// on that anchor's heading, and the whole field raised as one to clear the ground. Detail on the
/// anchor delegation and the injected terrain sampler: this module's docs/architecture.md entry.
/// ⚠ Not a splitscreen spawner. Dogfight deliberately does not use this, since four dogfighters
/// abreast on one heading is an instant head-on merge; a stunt race and a co-op campaign mission
/// are its only callers.
/// ⚠ Scripted paths (solo flight, --vs, zone-less chapters, and a --det race) bypass this by never
/// constructing it, the caller picks the implementation once. Never add a bypass branch inside
/// this class; the race path's --det spawn guarantee is structural, not a runtime check.</summary>
public sealed class StartGrid : IFlightStarts
{
    /// <summary>TUNE: default metres between neighbouring grid slots, measured across the line;
    /// overridable as <c>startGrid.slotSpacing</c>. Judged at the controls in splitscreen.</summary>
    public const float SlotSpacingDefault = 60f;

    /// <summary>TUNE: default metres of air the lowest slot must have under it before the field
    /// is left alone; overridable as <c>startGrid.groundClearance</c>. Deliberately loose against
    /// the known airframe-collision overhang; judged at the controls with the grid.</summary>
    public const float GroundClearanceDefault = 100f;

    /// <summary>Metres every slot of a shared field keeps from every AI aircraft start: the
    /// escort law's own separation round a leader (<see cref="AiEscort.SeparationM"/>). That push
    /// holds the distance from the leader alone. The avoidance nudge acts only on a closing pair,
    /// so the start itself is kept clear. Derivation: docs/org/aiPilot.md, "The escort law".</summary>
    public const float AiClearanceM = AiEscort.SeparationM;

    /// <summary>The farthest the line moves either way, in slot spacings. It is a four-seat line's
    /// span plus one, so a moved field still opens beside the authored start. A judgement,
    /// not a decode; every shipped mission clears inside it (docs/org/aiPilot.md).</summary>
    public const int MaxShiftSpacings = 4;

    /// <summary>TUNE: the least gain in nearest-AI metres, over the centred line, that moves a field
    /// no line inside the cap clears. Below it the field stays centred. A judgement: about a
    /// second of flight at a <c>PLAYER_INIT</c> speed (docs/org/aiPilot.md).</summary>
    public const float MinFallbackGainM = AiClearanceM / 4f;

    // The ground probe's column round a slot, metres. It starts above the slot, so a slot fanned
    // into a hillside finds the surface rather than the terrain it is buried in.
    private const float ProbeAboveM = 2000f;
    private const float ProbeBelowM = 20000f;

    // The sideways search's step, metres.
    private const float ShiftStepM = 10f;

    private readonly SpawnPicker _picker;
    private readonly Func<Vector3, float?> _groundAt;
    private readonly IReadOnlyList<Vector3> _keepClear;

    /// <param name="picker">Resolves the anchor. The grid delegates to it rather than reimplementing
    /// any part of spawn resolution.</param>
    /// <param name="groundAt">World height of the ground under a point, or null when nothing was
    /// found there.</param>
    /// <param name="keepClear">The AI aircraft starts the line keeps <see cref="AiClearanceM"/>
    /// from, or none.</param>
    public StartGrid(SpawnPicker picker, Func<Vector3, float?> groundAt, IReadOnlyList<Vector3>? keepClear = null)
    {
        _picker = picker;
        _groundAt = groundAt;
        _keepClear = keepClear ?? Array.Empty<Vector3>();
    }

    /// <summary>The world height under <paramref name="at"/>, or null when the column hit nothing.
    /// The production sampler's cast. ⚠ World layer only, never aircraft: a placement pick must not
    /// stack a slot on a plane.</summary>
    public static float? GroundUnder(PhysicsDirectSpaceState3D space, Vector3 at)
    {
        var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(
            at + (Vector3.Up * ProbeAboveM), at - (Vector3.Up * ProbeBelowM), CollisionLayers.World));
        return hit.Count > 0 ? hit["position"].AsVector3().Y : null;
    }

    /// <summary>The whole field as one starting line across the anchor heading: slot <c>i</c> of
    /// <c>n</c> sits <c>(i - (n-1)/2) * SlotSpacing</c> metres from the anchor. A field of two or
    /// more then moves sideways, within <see cref="MaxShiftSpacings"/>, by the least that keeps it
    /// <see cref="AiClearanceM"/> from every AI start. Every pilot faces the
    /// anchor's heading. ⚠ Raise the entire field by the worst slot's ground, never each plane by
    /// its own (this module's docs/architecture.md entry).</summary>
    public IReadOnlyList<FlightStart> ChooseStarts(IReadOnlyList<SpawnPoint>? spawns,
        ZrdrSet missionZrdr, int spawnBase, int playerCount)
    {
        // Read-through at the point of use, once per session: the grid is constructed at session
        // build and asked exactly once, so this is also the moment the values in force are logged.
        float spacing = Config.GetFloat("startGrid.slotSpacing", SlotSpacingDefault);
        float clearance = Config.GetFloat("startGrid.groundClearance", GroundClearanceDefault);

        var (anchorPos, anchorLookAt) = _picker.ChooseSpawn(spawns, missionZrdr, spawnBase, 0, "grid anchor ");
        // One start state for the whole grid, from the picker, so every slot begins on the same
        // throttle and speed. Deriving it per slot is the mixed-grid unfairness the grid exists
        // to remove, in the one coordinate the slot geometry does not control.
        var (throttle, speed) = _picker.StartState(spawns, missionZrdr);

        // The heading comes from the anchor's own pos→look-at pair, never from the spawn's
        // HeadingDeg: the --pos override has no heading field, and re-reading the list entry would
        // silently ignore --direction.
        var dir = anchorLookAt - anchorPos;
        dir = dir.LengthSquared() < 1e-6f ? Vector3.Forward : dir.Normalized();
        var across = dir.Cross(Vector3.Up);
        // Straight up or down has no perpendicular in the horizontal plane. Nothing in the spawn
        // data can produce it (every emitted spawn is level), but --direction=0,1,0 can.
        across = across.LengthSquared() < 1e-6f ? Vector3.Right : across.Normalized();

        // The line moves sideways only, so the field keeps its heading and spacing, and only by
        // the least that clears every AI start. A lone pilot never moves off the anchor.
        var (slots, lift, unprobed) = Layout(anchorPos, across, playerCount, spacing, clearance, 0f);
        float shift = 0f;
        if (playerCount > 1 && _keepClear.Count > 0)
        {
            float best = NearestAi(slots);
            float centredNearest = best;
            var centred = (0f, slots, lift, unprobed);
            int steps = (int)(MaxShiftSpacings * spacing / ShiftStepM);
            // Least shift first; at each step the right of the heading is tried before the left.
            for (int k = 1; best < AiClearanceM && k <= 2 * steps; k++)
            {
                float tryShift = (k + 1) / 2 * ShiftStepM * (k % 2 == 1 ? 1f : -1f);
                var tried = Layout(anchorPos, across, playerCount, spacing, clearance, tryShift);
                float near = NearestAi(tried.Slots);
                if (near > best)
                {
                    (best, shift, slots, lift, unprobed) = (near, tryShift, tried.Slots, tried.Lift, tried.Unprobed);
                }
            }
            if (best < AiClearanceM && best - centredNearest < MinFallbackGainM)
            {
                Log.Warn("flight", $"grid found no line {AiClearanceM:0}m clear of the {_keepClear.Count} AI starts within {MaxShiftSpacings} spacings, and none gains {MinFallbackGainM:0}m on the centred line: kept centred, nearest {centredNearest:0}m");
                (shift, slots, lift, unprobed) = centred;
            }
            else if (best < AiClearanceM)
            {
                Log.Warn("flight", $"grid found no line {AiClearanceM:0}m clear of the {_keepClear.Count} AI starts within {MaxShiftSpacings} spacings, least bad moved {shift:+0;-0}m, nearest {best:0}m (centred {centredNearest:0}m)");
            }
            else if (shift != 0f)
            {
                Log.Info("flight", $"grid moved {shift:+0;-0}m across the heading to clear the {_keepClear.Count} AI starts, nearest {best:0}m");
            }
        }
        // A slot with no ground under it asks for no lift, but says so: silence would read the
        // same as flat ground at sea level, and a whole-field miss means a broken sampler.
        if (unprobed > 0)
        {
            Log.Warn("flight", $"grid found no ground under {unprobed}/{playerCount} slots, field not raised on their account");
        }

        // The heading every slot shares, back in the units the spawn data states it in, so the
        // grid's lines read against the anchor's own line above them. The +360 before the wrap is
        // what keeps a due-north field from printing IEEE negative zero as "heading=-0°".
        float headingDeg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(-dir.X, -dir.Z)) + 360f, 360f);

        // ⚠ This per-slot line is the primary field instrument, not a convenience: the grid is
        // not photographable (chase-cam panes put a neighbour outside the frustum).
        var starts = new FlightStart[playerCount];
        for (int i = 0; i < playerCount; i++)
        {
            var pos = slots[i];
            starts[i] = new FlightStart(pos, pos + dir, throttle, speed);
            Log.Info("flight", $"spawn [P{i + 1} grid slot {i + 1} of {playerCount}] pos=({pos.X:0},{pos.Y:0},{pos.Z:0}) heading={headingDeg:0}° spacing={spacing:0.#}m lift={lift:0.#}m shift={shift:0}m");
        }
        return starts;
    }

    // One candidate line, moved `shift` metres across the heading and lifted as one. It also
    // returns the lift and how many slots the ground probe missed.
    private (Vector3[] Slots, float Lift, int Unprobed) Layout(Vector3 anchorPos, Vector3 across,
        int playerCount, float spacing, float clearance, float shift)
    {
        var slots = new Vector3[playerCount];
        for (int i = 0; i < playerCount; i++)
        {
            slots[i] = anchorPos + across * ((i - (playerCount - 1) / 2f) * spacing + shift);
        }

        float lift = 0f;
        int unprobed = 0;
        foreach (var slot in slots)
        {
            if (_groundAt(slot) is not { } ground)
            {
                unprobed++;
                continue;
            }
            lift = Mathf.Max(lift, ground + clearance - slot.Y);
        }
        lift = Mathf.Max(lift, 0f);
        for (int i = 0; i < playerCount; i++)
        {
            slots[i] += Vector3.Up * lift;
        }
        return (slots, lift, unprobed);
    }

    // The distance from the nearest lifted slot to the nearest AI start.
    private float NearestAi(Vector3[] slots)
    {
        float nearest = float.MaxValue;
        foreach (var slot in slots)
        {
            foreach (var ai in _keepClear)
            {
                nearest = Mathf.Min(nearest, slot.DistanceTo(ai));
            }
        }
        return nearest;
    }
}
