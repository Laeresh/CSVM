using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The words and rules of the career's gang roster, engine-free: a saved gang's label, the new gang's
/// name as typed and why it cannot start. The logbook's open log adds a gang's figures and what's next. The roster page, <see cref="CareerRosterPage"/>, lays them out.
/// </summary>
internal static class CareerRosterContent
{
    /// <summary>A saved gang's row, marked once its career is over.</summary>
    public static string GangLabel(CareerFeature career, string gang)
    {
        ArgumentNullException.ThrowIfNull(career);
        return gang + (career.IsFinished(gang) ? " (finished)" : string.Empty);
    }

    /// <summary>A saved gang's figures on its open log: when it was last saved, its day, cash, planes and crew.</summary>
    public static List<string> Summary(CareerState state, DateTime saved)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new List<string>
        {
            "Last saved " + saved.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture),
            string.Format(CultureInfo.InvariantCulture, "Day {0}, week {1}", state.Day, (state.Day / CareerTunes.DaysPerWeek) + 1),
            "Cash " + CareerWords.Money(state.Ledger.Cash),
            string.Format(CultureInfo.InvariantCulture, "Planes {0}", state.Planes.Count),
            string.Format(CultureInfo.InvariantCulture, "Crew {0}", state.Hands.Crew.Count),
        };
    }

    /// <summary>The gang of <paramref name="gangs"/> last flown, the one saved most recently, which the shelf marks with
    /// its ribbon. A sortie's return saves, but so does any change at the hub. Null for no gangs.</summary>
    public static string? LastFlown(CareerFeature career, IReadOnlyList<string> gangs)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(gangs);
        return gangs.Count == 0 ? null : gangs.MaxBy(career.SavedAt);
    }

    /// <summary>What's next for a saved gang, in the Chart's words: the taken contract (or a finished career's end), else
    /// the first of the coming events.</summary>
    public static List<string> Next(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Finished || state.Jobs.ActiveContract != null
            ? CareerChartContent.Orders(state).Take(2).ToList()
            : CareerChartContent.Coming(state).Take(1).ToList();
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
