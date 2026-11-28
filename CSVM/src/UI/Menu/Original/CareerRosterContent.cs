using System;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The words and rules of the career's gang roster, engine-free: a saved gang's label, the new gang's
/// name as typed and why it cannot start. The roster page, <see cref="CareerRosterPage"/>, lays them out.
/// </summary>
internal static class CareerRosterContent
{
    /// <summary>A saved gang's row, marked once its career is over.</summary>
    public static string GangLabel(CareerFeature career, string gang)
    {
        ArgumentNullException.ThrowIfNull(career);
        return gang + (career.IsFinished(gang) ? " (finished)" : string.Empty);
    }

    /// <summary>Why the name box's draft cannot start a gang, said only once something is typed.</summary>
    public static string? Refusal(CareerFeature career, string draft)
    {
        ArgumentNullException.ThrowIfNull(career);
        return draft.Length > 0 ? career.NameRefusal(draft) : null;
    }

    /// <summary>The draft after <paramref name="typed"/> and an erase: printable ASCII only, up to the name limit.</summary>
    public static string Typed(string draft, string typed, bool erase)
    {
        ArgumentNullException.ThrowIfNull(typed);
        foreach (char c in typed)
        {
            if (c is >= ' ' and < (char)127 && draft.Length < CareerFeature.NameLimit)
            {
                draft += c;
            }
        }

        return erase && draft.Length > 0 ? draft[..^1] : draft;
    }
}
