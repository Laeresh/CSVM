using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's crew page shows, pure over the career's state. That is each member's morale cell and
/// caption lines, a pilot's raise rows and their costs, and the recruits' lines and HIRE's refusal. The
/// Articles' line and tags are here too. The crew page, <see cref="CareerCrewPage"/>, lays them out and acts on them.
/// </summary>
internal static class CareerCrewContent
{
    /// <summary>The pilot skills in raise-row order.</summary>
    public static readonly PilotSkill[] Skills = Enum.GetValues<PilotSkill>();

    /// <summary>The Articles in row order.</summary>
    public static readonly ArticlesMode[] ArticlesModes = Enum.GetValues<ArticlesMode>();

    // The pilot skills' words on the crew page.
    private static readonly string[] SkillWords = { "Gun", "Air", "Nerve", "Team" };

    /// <summary>Skill <paramref name="s"/>'s word (an index into <see cref="Skills"/>), as the raise rows write it.</summary>
    public static string SkillWord(int s) => SkillWords[s];

    /// <summary>A pilot's raise row for skill <paramref name="s"/> (an index into <see cref="Skills"/>): its word and rating.</summary>
    public static string RaiseLabel(CrewMember member, int s) =>
        string.Format(CultureInfo.InvariantCulture, "{0} {1}", SkillWords[s], member[Skills[s]]);

    /// <summary>Whether a raise row is live: the banked experience covers the point, below the top rating.</summary>
    public static bool CanRaise(CareerState state, CrewMember member, PilotSkill skill) =>
        RaiseCost(state, member, skill) is { } cost && cost <= member.Experience;

    /// <summary>Why HIRE is refused for a recruit, or null: full quarters, then the fee past the cash.</summary>
    public static string? HireRefusal(CareerState state, CrewMember recruit) =>
        state.Hands.QuartersFull ? QuartersFull : state.Ledger.CanAfford(state.Hands.HireFee(recruit)) ? null : NoCash;

    /// <summary>A member's morale cell on the name row, none for the captain. It is marked when it costs the gang:
    /// leaving at the next port, angry enough for a mutiny, or low and flying a step lower.</summary>
    public static (string Text, bool Marked)? MoraleCell(CareerState state, CrewMember member)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(member);
        if (member.Role == CrewRole.Captain)
        {
            return null;
        }

        var t = state.Tunes;
        string mark = Articles.Leaves(member, t) ? ", leaving" : Articles.Angry(member, t) ? ", angry" : Articles.SkillPenalty(member, t) > 0 ? ", low" : string.Empty;
        return (string.Format(CultureInfo.InvariantCulture, "morale {0}{1}", member.Morale, mark), mark.Length > 0);
    }

    /// <summary>A crew member's caption lines under the name, a pilot's under its raise rows. Each stays within
    /// 42 characters, which the left page's 320 px holds at the caption size. The wage is the Articles' in force.</summary>
    public static List<string> CrewLines(CareerState state, CrewMember member)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(member);
        var lines = new List<string>();
        int wage = Articles.WageOf(member, state.Hands.ArticlesMode, state.Tunes);
        switch (member.Role)
        {
            case CrewRole.Captain:
                lines.Add("Captain; " + Record(member));
                break;
            case CrewRole.Pilot:
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Pilot, {0} a week; {1}", Money(wage), Record(member)));
                var costs = Skills.Select(s => RaiseCost(state, member, s)?.ToString(CultureInfo.InvariantCulture) ?? "-");
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Exp {0}; a point costs {1}", member.Experience, string.Join(", ", costs)));
                lines.Add(member.Traits == PilotTraits.None ? "No traits" : member.Traits.ToString());
                break;
            default:
                lines.Add(GroundLine(member, wage));
                break;
        }

        if (!member.IsFit)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "{0}, {1} day(s) left",
                member.Injury == InjuryState.Wounded ? "Wounded" : "Badly hurt", member.InjuryDaysLeft));
        }

        return lines;
    }

    /// <summary>A recruit's two caption lines under the name: role, wage and a pilot's traits, then the skills.</summary>
    public static List<string> RecruitLines(CrewMember recruit)
    {
        ArgumentNullException.ThrowIfNull(recruit);
        if (!recruit.IsPilot)
        {
            return new List<string> { GroundLine(recruit, recruit.Wage) };
        }

        string traits = recruit.Traits == PilotTraits.None ? string.Empty : ", " + recruit.Traits;
        return new List<string>
        {
            string.Format(CultureInfo.InvariantCulture, "Pilot, {0} a week{1}", Money(recruit.Wage), traits),
            string.Join(", ", Skills.Select((s, i) => string.Format(CultureInfo.InvariantCulture, "{0} {1}", SkillWords[i], recruit[s]))),
        };
    }

    /// <summary>The Articles line under the choices: those in force, and those signed with the day they take effect. The
    /// scrapbook's adds the <paramref name="hint"/> that a first-day choice takes effect at once; the logbook writes no hints.</summary>
    public static string ArticlesLine(CareerState state, bool hint = true) => state.Hands.ArticlesSigned is { } signed
        ? string.Format(CultureInfo.InvariantCulture, "{0} in force; {1} from payday, day {2}.", state.Hands.ArticlesMode, signed, state.NextPayday)
        : state.Hands.ArticlesMode + " in force." + (hint && state.Day == 0 ? " A choice takes effect now." : string.Empty);

    /// <summary>The crew spread's heading: the crew against the quarters' bunks, as the hangar's heads its deck.</summary>
    public static string CrewHeading(CareerState state) =>
        string.Format(CultureInfo.InvariantCulture, "THE CREW, {0} OF {1}", state.Hands.Crew.Count, state.Zeppelin.CrewQuartersCap);

    /// <summary>The weekly wage bill of the Articles in force, which each payday charges.</summary>
    public static string WageBillLine(CareerState state) =>
        string.Format(CultureInfo.InvariantCulture, "Wage bill {0} a week", Money(state.Hands.WageBill));

    /// <summary>A member's line under the name in the crew spread's list: the hurt member's injury, else the first caption line.</summary>
    public static string ListLine(CareerState state, CrewMember member)
    {
        var lines = CrewLines(state, member);
        return member.IsFit ? lines[0] : lines[^1];
    }

    /// <summary>What Articles <paramref name="mode"/> pay a hand: a wage, a share, or both.</summary>
    public static string ArticlesPay(CareerTunes t, ArticlesMode mode)
    {
        ArgumentNullException.ThrowIfNull(t);
        return mode switch
        {
            ArticlesMode.Shares => string.Format(CultureInfo.InvariantCulture, "No wage; {0:0.#} % of each fee and sale a hand", t.SharesShare * 100),
            ArticlesMode.Mixed => string.Format(CultureInfo.InvariantCulture, "{0:0} % of the wage and {1:0.#} % a hand", t.MixedWageShare * 100, t.MixedShare * 100),
            _ => "The full asking wage, no share",
        };
    }

    /// <summary>An Articles choice's tag: what it pays a hand and the wage bill it would make, none of which the page shows.</summary>
    public static string[] ArticlesTip(CareerState state, ArticlesMode mode)
    {
        ArgumentNullException.ThrowIfNull(state);
        var t = state.Tunes;
        return new[]
        {
            mode.ToString(),
            ArticlesPay(t, mode),
            string.Format(CultureInfo.InvariantCulture, "Greedy hands take x{0:0.##} of a share", t.GreedyShareFactor),
            string.Format(CultureInfo.InvariantCulture, "Wage bill {0} a week", Money(state.Hands.Crew.Sum(c => Articles.WageOf(c, mode, t)))),
        };
    }

    // What a point of skill costs a pilot, null at the top rating.
    private static int? RaiseCost(CareerState state, CrewMember pilot, PilotSkill skill) =>
        pilot[skill] < CrewMember.MaxSkill ? state.Tunes.SkillPointCosts[pilot[skill]] : null;

    private static string Record(CrewMember member) =>
        string.Format(CultureInfo.InvariantCulture, "sorties {0}, kills {1}", member.Sorties, member.Kills);

    private static string GroundLine(CrewMember member, int wage) =>
        string.Format(CultureInfo.InvariantCulture, "{0}, skill {1}, {2} a week", member.Role, member.Skill, Money(wage));
}
