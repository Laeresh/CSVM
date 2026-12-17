using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The words and rules of the career's gang roster, engine-free: a saved gang's label, the new gang's
/// name and options, and why it cannot start. The logbook's open log adds a gang's figures, options and what's next. The roster page, <see cref="CareerRosterPage"/>, lays them out.
/// </summary>
internal static class CareerRosterContent
{
    /// <summary>The blank log's option rows: region, position, economy, pilot death, second chances, Ironman.</summary>
    public const int OptionRows = 6;

    /// <summary>The second chances row, greyed under Ironman.</summary>
    public const int SecondChancesRow = 4;

    /// <summary>A saved gang's row, marked once its career is over.</summary>
    public static string GangLabel(CareerFeature career, string gang)
    {
        ArgumentNullException.ThrowIfNull(career);
        return career.IsFinished(gang) ? Lines.Format("career.finished", gang) : gang;
    }

    /// <summary>A saved gang's figures on its open log: when it was last saved, its day, cash, planes and crew.</summary>
    public static List<string> Summary(CareerState state, DateTime saved)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new List<string>
        {
            Lines.Format("career.last_saved", saved.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture)),
            Lines.Format("career.day_week", state.Day, (state.Day / CareerTunes.DaysPerWeek) + 1),
            Lines.Format("career.cash", CareerWords.Money(state.Ledger.Cash)),
            Lines.Format("career.plane_count", state.Planes.Count),
            Lines.Format("career.crew_count", state.Hands.Crew.Count),
        };
    }

    /// <summary>A saved gang's options on its open log: region and position, economy, then Ironman, pilot death off and
    /// second chances off where they hold. Ironman's own loss of second chances goes unsaid.</summary>
    public static List<string> Options(CareerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var lines = new List<string> { string.Concat(options.Region.ToString(), ", ", Position(options.Position)), Lines.Format("career.economy_line", options.Economy) };
        lines.AddRange(new[] { (options.Ironman, Lines.Text("career.ironman")), (!options.PilotDeath, Lines.Text("career.pilot_death_off")), (!options.SecondChances && !options.Ironman, Lines.Text("career.second_chances_off")) }
            .Where(f => f.Item1).Select(f => f.Item2));
        return lines;
    }

    /// <summary>The blank log's option row <paramref name="row"/> of <see cref="OptionRows"/>: what it sets and its value.</summary>
    public static string OptionLine(CareerOptions options, int row)
    {
        ArgumentNullException.ThrowIfNull(options);
        static string OnOff(bool on) => on ? Lines.Text("career.on") : Lines.Text("career.off");
        return row switch
        {
            0 => Lines.Format("career.region", options.Region),
            1 => Lines.Format("career.position", Position(options.Position)),
            2 => Lines.Format("career.economy_option", options.Economy),
            3 => Lines.Format("career.pilot_death", OnOff(options.PilotDeath)),
            4 => Lines.Format("career.second_chances", OnOff(options.SecondChances)),
            _ => Lines.Format("career.ironman_option", OnOff(options.Ironman)),
        };
    }

    /// <summary>Whether option row <paramref name="row"/> steps: second chances stands greyed under Ironman.</summary>
    public static bool Steps(CareerOptions options, int row) => row != SecondChancesRow || !(options ?? throw new ArgumentNullException(nameof(options))).Ironman;

    /// <summary><paramref name="options"/> with row <paramref name="row"/> stepped one value along, wrapping; a switch
    /// flips either way. Ironman off gives second chances back.</summary>
    public static CareerOptions Step(CareerOptions options, int row, int direction)
    {
        ArgumentNullException.ThrowIfNull(options);
        return row switch
        {
            0 => options with { Region = Cycle(options.Region, direction) },
            1 => options with { Position = Cycle(options.Position, direction) },
            2 => options with { Economy = Cycle(options.Economy, direction) },
            3 => options with { PilotDeath = !options.PilotDeath },
            SecondChancesRow => options with { SecondChances = !options.SecondChances },
            _ => options.Ironman ? options with { Ironman = false, SecondChances = true } : options with { Ironman = true },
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

    private static string Position(StartingPosition position) => position == StartingPosition.DebtRidden ? Lines.Text("career.debt_ridden") : position.ToString();

    private static T Cycle<T>(T value, int direction)
        where T : struct, Enum
    {
        var all = Enum.GetValues<T>();
        return all[(Array.IndexOf(all, value) + Math.Sign(direction) + all.Length) % all.Length];
    }
}
