using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.Utils;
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
    private static string[] SkillWords => new[] { Lines.Text("career_crew.const"), Lines.Text("career_crew.draw"), Lines.Text("career_crew.eye"), Lines.Text("career_crew.hand"), Lines.Text("career_crew.touch"), Lines.Text("career_crew.sense") };

    /// <summary>Skill <paramref name="s"/>'s word (an index into <see cref="Skills"/>), as the raise rows write it.</summary>
    public static string SkillWord(int s) => SkillWords[s];

    /// <summary>What skill <paramref name="s"/> does for the plane a player flies, the captain or a co-op guest in the pilot's seat.
    /// Null with <see cref="PilotStatsSetting"/> off, when it does nothing.</summary>
    public static string? PlayerTip(int s) => !PilotStatsSetting.Active ? null : Lines.Text(Skills[s] switch
    {
        PilotSkill.Constitution => "career_crew.constitution_player",
        PilotSkill.QuickDraw => "career_crew.quick_draw_player",
        PilotSkill.DeadEye => "career_crew.dead_eye_player",
        PilotSkill.SteadyHand => "career_crew.steady_hand_player",
        PilotSkill.NaturalTouch => "career_crew.natural_touch_player",
        _ => "career_crew.sixth_sense_player",
    });

    /// <summary>Skill <paramref name="s"/>'s tag on the captain's file: its full name, then what it does in the player's hands.</summary>
    public static string[] CaptainTip(int s) => new[] { SkillTip(s)[0], PlayerTip(s) ?? Lines.Text("career_crew.stats_off") };

    /// <summary>Skill <paramref name="s"/>'s tag on a pilot's file: its full name, what a higher rating does, and what it does for a guest.</summary>
    public static string[] SkillTip(int s)
    {
        var (_, name, tip) = PilotStats.Single(p => p.Skill == Skills[s]);
        return PlayerTip(s) is { } felt ? new[] { name, tip, Lines.Format("career_crew.guest_player", felt) } : new[] { name, tip };
    }

    /// <summary>The tag of a line that writes all six skills: each one's word and what a higher rating does.</summary>
    public static string[] SkillsTip() => Skills.Select((_, s) => SkillWords[s] + ": " + SkillTip(s)[1]).Prepend(Lines.Text("career_crew.skills_line")).ToArray();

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
        string mark = Articles.Leaves(member, t) ? Lines.Text("career_crew.leaving") : Articles.Angry(member, t) ? Lines.Text("career_crew.angry") : Articles.SkillPenalty(member, t) > 0 ? Lines.Text("career_crew.low") : string.Empty;
        return (Lines.Format("career_crew.morale", member.Morale, mark), mark.Length > 0);
    }

    /// <summary>What moved a member's morale last (G86), written under the morale cell; null before the first move.</summary>
    public static string? MoraleCauseWords(CrewMember member) => (member ?? throw new ArgumentNullException(nameof(member))).MoraleCause switch
    {
        MoraleCause.Payday => Lines.Text("career_crew.payday"),
        MoraleCause.Unpaid => Lines.Text("career_crew.wages_unpaid"),
        MoraleCause.Share => Lines.Text("career_crew.share_paid"),
        MoraleCause.ThinShares => Lines.Text("career_crew.shares_too_small"),
        MoraleCause.RichShares => Lines.Text("career_crew.good_shares"),
        MoraleCause.Won => Lines.Text("career_crew.job_won"),
        MoraleCause.Failed => Lines.Text("career_crew.job_failed"),
        MoraleCause.Abandoned => Lines.Text("career_crew.job_dropped"),
        MoraleCause.WingmanDown => Lines.Text("career_crew.wingman_shot_down"),
        MoraleCause.Killed => Lines.Text("career_crew.comrade_killed"),
        MoraleCause.CodeBroken => Lines.Text("career_crew.code_broken"),
        MoraleCause.LongTrip => Lines.Text("career_crew.long_trip"),
        MoraleCause.DuelWon => Lines.Text("career_crew.duel_won"),
        MoraleCause.DuelLost => Lines.Text("career_crew.duel_lost"),
        MoraleCause.Event => Lines.Text("career_crew.an_event"),
        MoraleCause.ShortRations => Lines.Text("career_crew.short_rations"),
        MoraleCause.Recruited => Lines.Text("career_crew.taken_captive"),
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
                lines.Add(Lines.Format("career_crew.captain", Record(member)));
                if (member.Settled)
                {
                    lines.Add(LevelLine(state, member));
                }

                break;
            case CrewRole.Pilot:
                // The traits stand at this line's end, each a cell of its own with its tag (CareerCrewSpread).
                lines.Add(Lines.Format("career_crew.pilot_a_week", Money(wage)));
                lines.Add(Lines.Format("career_crew.record", Record(member)));
                lines.Add(LevelLine(state, member));
                break;
            default:
                lines.Add(GroundLine(member, wage));
                break;
        }

        if (member.Downed)
        {
            lines.Add(Lines.Text("career_crew.down_behind_the_lines"));
        }
        else if (!member.IsFit)
        {
            lines.Add(member.Injury == InjuryState.Wounded ? Lines.Format("career_crew.wounded_left", CareerWords.Days(member.InjuryDaysLeft)) : Lines.Format("career_crew.badly_hurt_left", CareerWords.Days(member.InjuryDaysLeft)));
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
            Lines.Format("career_crew.pilot_a_week", Money(recruit.Wage)),
            string.Join(" ", Skills.Select((s, i) => string.Format(CultureInfo.InvariantCulture, "{0} {1}", SkillWords[i], recruit[s]))),
        };
    }

    /// <summary>The Articles line under the choices: those in force, and those signed with the day they take effect. The
    /// caller may add the <paramref name="hint"/> that a first-day choice takes effect at once; the Crew spread writes none.</summary>
    public static string ArticlesLine(CareerState state, bool hint = true) => state.Hands.ArticlesSigned is { } signed
        ? Lines.Format("career_crew.in_force_from_payday", state.Hands.ArticlesMode, signed, state.NextPayday)
        : hint && state.Day == 0 ? Lines.Format("career_crew.in_force_a_choice", state.Hands.ArticlesMode)
        : Lines.Format("career_crew.in_force", state.Hands.ArticlesMode);

    /// <summary>The crew spread's heading: the crew against the quarters' bunks, as the hangar's heads its deck.</summary>
    public static string CrewHeading(CareerState state) =>
        Lines.Format("career_crew.the_crew_of", state.Hands.Crew.Count, state.Zeppelin.CrewQuartersCap);

    /// <summary>The weekly wage bill of the Articles in force, which each payday charges.</summary>
    public static string WageBillLine(CareerState state) => state.Hands.ArticlesMode == ArticlesMode.Shares && state.Day >= CareerTunes.DaysPerWeek
        ? Lines.Format("career_crew.shares_of_the_wage", state.Hands.SharesAgainstWages * 100)
        : Lines.Format("career_crew.wage_bill_a_week", Money(state.Hands.WageBill));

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
            ArticlesMode.Shares => Lines.Format("career_crew.no_wage_of_each", t.Crew.SharesShare * 100),
            ArticlesMode.Mixed => Lines.Format("career_crew.of_the_wage_and", t.Crew.MixedWageShare * 100, t.Crew.MixedShare * 100),
            _ => Lines.Text("career_crew.the_full_asking_wage"),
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
            Lines.Format("career_crew.greedy_hands_take_x", t.Crew.GreedyShareFactor),
            Lines.Format("career_crew.wage_bill_a_week", Money(state.Hands.Crew.Sum(c => Articles.WageOf(c, mode, t)))),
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
        string[] body = trait switch
        {
            PilotTraits.Gunslinger => new[]
            {
                Lines.Format("career_crew.aim_and_firing_cone", t.GunslingerDeadEyeBonus, t.GunslingerQuickDrawBonus, CrewMember.MaxSkill),
                Lines.Text("career_crew.fires_more_rounds_and"),
            },
            PilotTraits.Careful => new[] { Lines.Format("career_crew.repairs_to_the_plane", (1 - t.CarefulRepairShare) * 100) },
            PilotTraits.Hothead => new[] { Lines.Text("career_crew.starts_each_sortie_on"), Lines.Text("career_crew.ignores_cover_me_obeys") },
            PilotTraits.Greedy => new[]
            {
                Lines.Format("career_crew.asks_x_the_wage", t.Crew.GreedyWageFactor),
                Lines.Format("career_crew.takes_x_a_share", t.Crew.GreedyShareFactor),
            },
            PilotTraits.Loyal => new[]
            {
                Lines.Text("career_crew.never_joins_a_mutiny"),
                Lines.Format("career_crew.loses_morale_for_each", t.Crew.MoraleCodeBroken, string.Join(Lines.Text("career_crew.or"), t.Crew.CodeBreakingJobs.Select(j => Words(j).ToLowerInvariant()))),
            },
            PilotTraits.RivalAce => new[] { Lines.Format("career_crew.flew_as_an_ace", Factions.Shipped.Of(member.Rival)?.Name ?? member.Rival ?? Lines.Text("career_crew.a_rival_gang")) },
            _ => throw new ArgumentOutOfRangeException(nameof(trait), trait, "one trait, not none or several"),
        };
        return body.Prepend(Words(trait)).ToArray();
    }

    private static string LevelLine(CareerState state, CrewMember member) =>
        Lines.Format("career_crew.level_exp_of_points", member.Level, member.Experience, member.NextLevelCost(state.Tunes), member.StatPoints);

    private static string Record(CrewMember member) =>
        Lines.Format("career_crew.sorties_kills_crashes", member.Sorties, member.Kills, member.Crashes);

    private static string GroundLine(CrewMember member, int wage) =>
        Lines.Format("career_crew.skill_a_week", member.Role, member.Skill, Money(wage));
}
