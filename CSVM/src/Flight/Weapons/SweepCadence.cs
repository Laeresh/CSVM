using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>The original's alternate-frame collision sweep (<c>FUN_0048d7f0</c>'s parity gate,
/// docs/org/flightModel.md "Collision response"): an aircraft sweeps on every other sim step, and
/// a skipped step's motion is carried into the next sweep rather than lost, which is the
/// <c>obj+0x6B0</c> accumulator. Pure, so a suite drives it without a node.
/// ⚠ The parity gates the SWEEP, never the spend. A contact the sweep resolves always spends the
/// damage pair; gating the spend instead lets a contact resolved on the other step place and bounce
/// the airframe for free, and a bounce that clears the surface before the next step never spends
/// at all. That is the defect this replaced.</summary>
public sealed class SweepCadence
{
    private bool _onParity;
    private Vector3? _skippedFrom;
    private Vector3? _heldFrom;

    /// <summary>How many sim steps the last sweep's motion spans: 1 after a reset, 2 once it carries a
    /// skipped step. It is 0 from a held origin, whose motion spans a whole grace.</summary>
    public int Steps { get; private set; }

    /// <summary>Back to the phase a fresh airframe starts on: the next step sweeps, from wherever
    /// it enters.</summary>
    public void Reset()
    {
        _onParity = false;
        _skippedFrom = null;
        _heldFrom = null;
    }

    /// <summary>Pins the next sweep's origin at <paramref name="from"/> until a sweep runs. The
    /// first sweep after a ram's grace then spans the whole grace, against world and aircraft
    /// alike (docs/org/flightModel.md, "Two per-object timers"). The earliest pin stands.</summary>
    public void Hold(Vector3 from) => _heldFrom ??= from;

    /// <summary>Advances one sim step. <paramref name="entering"/> is the position the step
    /// entered with, before the plant moved. Answers whether this step sweeps, and from where. The
    /// origin is a held one, else the pose the skipped step before it entered with, so the carried
    /// motion is swept whole. Right after a reset it is <paramref name="entering"/> itself.
    /// A <paramref name="suppressed"/> step (a grace window) sweeps nothing and keeps a held
    /// origin.</summary>
    public bool Advance(Vector3 entering, out Vector3 from, bool suppressed = false)
    {
        _onParity = !_onParity;
        if (!_onParity)
        {
            _skippedFrom = entering;
            from = entering;
            return false;
        }

        from = _heldFrom ?? _skippedFrom ?? entering;
        Steps = _heldFrom != null ? 0 : _skippedFrom != null ? 2 : 1;
        _skippedFrom = null;
        if (suppressed)
        {
            return false;
        }

        _heldFrom = null;
        return true;
    }
}
