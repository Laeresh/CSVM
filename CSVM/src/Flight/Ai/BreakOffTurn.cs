namespace CSVM.Flight.Ai;

/// <summary>One human's claim on the decoded break-off: at most one attacker per step flies it, the
/// original's <c>DAT_0064ee4d</c>. The original has one player and one flag. Here each human's
/// aircraft carries its own and clears it as it steps (docs/org/aiPilot.md "The break-off").</summary>
public sealed class BreakOffTurn
{
    private object? _holder;

    /// <summary>Claims the turn for <paramref name="pilot"/>; false while another pilot holds it.</summary>
    public bool TryTake(object pilot)
    {
        _holder ??= pilot;
        return ReferenceEquals(_holder, pilot);
    }

    /// <summary>Frees the turn for the next step.</summary>
    public void Clear() => _holder = null;
}
