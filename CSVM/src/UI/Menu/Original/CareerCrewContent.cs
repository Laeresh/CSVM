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
    private static readonly string[] SkillWords = { "Const", "Draw", "Eye", "Hand", "Touch", "Sense" };

    /// <summary>Skill <paramref name="s"/>'s word (an index into <see cref="Skills"/>), as the raise rows write it.</summary>
    public static string SkillWord(int s) => SkillWords[s];

    /// <summary>Skill <paramref name="s"/>'s tag: its full name, then what a higher rating does.</summary>
    public static string[] SkillTip(int s)
    {
        var (name, tip) = PilotStats.Single(p => p.Name == Words(Skills[s]));
        return new[] { name, tip };
    }

    /// <summary>The tag of a line that writes all six skills: each one's word and what a higher rating does.</summary>
    public static string[] SkillsTip() => Skills.Select((_, s) => SkillWords[s] + ": " + SkillTip(s)[1]).Prepend("Skills").ToArray();

    /// <summary>Whether a raise row is live: a stat point to spend, below the top rating.</summary>
    public static bool CanRaise(CareerState state, CrewMember member, PilotSkill skill) =>
        member.StatPoints > 0 && member[skill] < CrewMember.MaxSkill;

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

    /// <summary>What moved a member's morale last (G86), written under the morale cell; null before the first move.</summary>
    public static string? MoraleCauseWords(CrewMember member) => (member ?? throw new ArgumentNullException(nameof(member))).MoraleCause switch
    {
        MoraleCause.Payday => "payday",
        MoraleCause.Unpaid => "wages unpaid",
        MoraleCause.Share => "share paid",
        MoraleCause.Won => "job won",
        MoraleCause.Failed => "job failed",
        MoraleCause.Abandoned => "job dropped",
        MoraleCause.WingmanDown => "wingman shot down",
        MoraleCause.Killed => "comrade killed",
        MoraleCause.CodeBroken => "code broken",
        MoraleCause.LongTrip => "long trip",
        MoraleCause.DuelWon => "duel won",
        MoraleCause.DuelLost => "duel lost",
        MoraleCause.Event => "an event",
        MoraleCause.Recruited => "taken captive",
        _ => null,
    };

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
                // The traits stand at this line's end, each a cell of its own with its tag (CareerCrewSpread).
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Pilot, {0} a week", Money(wage)));
                lines.Add("Record: " + Record(member));
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Level {0}, exp {1} of {2}, points {3}", member.Level, member.Experience,
                    member.NextLevelCost(state.Tunes), member.StatPoints));
                break;
            default:
                lines.Add(GroundLine(member, wage));
                break;
        }

        if (member.Downed)
        {
            lines.Add("Down behind the lines");
        }
        else if (!member.IsFit)
        {
            lines.Add((member.Injury == InjuryState.Wounded ? "Wounded, " : "Badly hurt, ") + CareerWords.Days(member.InjuryDaysLeft) + " left");
        }

        return lines;
    }

    /// <summary>A recruit's two caption lines under the name: role and wage, then a pilot's skills. A pilot's traits stand at
    /// the first line's end, as on a member's file.</summary>
    public static List<string> RecruitLines(CrewMember recruit)
    {
        ArgumentNullException.ThrowIfNull(recruit);
        if (!recruit.IsPilot)
        {
            return new List<string> { GroundLine(recruit, recruit.Wage) };
        }

        return new List<string>
        {
            string.Format(CultureInfo.InvariantCulture, "Pilot, {0} a week", Money(recruit.Wage)),
            string.Join(" ", Skills.Select((s, i) => string.Format(CultureInfo.InvariantCulture, "{0} {1}", SkillWords[i], recruit[s]))),
        };
    }

    /// <summary>The Articles line under the choices: those in force, and those signed with the day they take effect. The
    /// caller may add the <paramref name="hint"/> that a first-day choice takes effect at once; the Crew spread writes none.</summary>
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

    /// <summary>The traits a pilot holds, in the enum's order, as their cells stand.</summary>
    public static PilotTraits[] TraitsOf(PilotTraits traits) =>
        Enum.GetValues<PilotTraits>().Where(t => t != PilotTraits.None && traits.HasFlag(t)).ToArray();

    /// <summary>A trait's tag: its word, then what it does in flight or aboard, the figures from the tunes. A Rival ace
    /// names the gang <paramref name="member"/> flew for.</summary>
    public static string[] TraitTip(CareerState state, CrewMember member, PilotTraits trait)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(member);
        var t = state.Tunes;
        string F(string format, params object[] args) => string.Format(CultureInfo.InvariantCulture, format, args);
        string[] body = trait switch
        {
            PilotTraits.Gunslinger => new[]
            {
                F("Aim +{0} and firing cone +{1} in flight, up to {2}", t.GunslingerDeadEyeBonus, t.GunslingerQuickDrawBonus, CrewMember.MaxSkill),
                "Fires more rounds and rockets",
            },
            PilotTraits.Careful => new[] { F("Repairs to the plane last flown cost {0:0} % less", (1 - t.CarefulRepairShare) * 100) },
            PilotTraits.Hothead => new[] { "Starts each sortie on Engage at will", "Ignores Cover me; obeys every other order" },
            PilotTraits.Greedy => new[]
            {
                F("Asks x{0:0.##} the wage at hire", t.GreedyWageFactor),
                F("Takes x{0:0.##} a share under Shares or Mixed", t.GreedyShareFactor),
            },
            PilotTraits.Loyal => new[]
            {
                "Never joins a mutiny, never turns traitor",
                F("Loses {0} morale for each {1} flown", t.MoraleCodeBroken, string.Join(" or ", t.CodeBreakingJobs.Select(j => Words(j).ToLowerInvariant()))),
            },
            PilotTraits.RivalAce => new[] { "Flew as an ace for " + (Factions.Shipped.Of(member.Rival)?.Name ?? member.Rival ?? "a rival gang") },
            _ => throw new ArgumentOutOfRangeException(nameof(trait), trait, "one trait, not none or several"),
        };
        return body.Prepend(Words(trait)).ToArray();
    }

    private static string Record(CrewMember member) =>
        string.Format(CultureInfo.InvariantCulture, "sorties {0}, kills {1}, crashes {2}", member.Sorties, member.Kills, member.Crashes);

    private static string GroundLine(CrewMember member, int wage) =>
        string.Format(CultureInfo.InvariantCulture, "{0}, skill {1}, {2} a week", member.Role, member.Skill, Money(wage));
}
