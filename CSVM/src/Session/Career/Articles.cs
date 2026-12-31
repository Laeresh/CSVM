using System;
using System.Linq;

namespace CSVM.Session.Career;

/// <summary>How the Articles pay the crew. The save writes a mode by name.</summary>
public enum ArticlesMode
{
    /// <summary>A fixed weekly wage, the asking wage in full.</summary>
    Wages,

    /// <summary>No wage, a share of every contract's pay and salvage sale.</summary>
    Shares,

    /// <summary>A lower wage and a smaller share.</summary>
    Mixed,
}

/// <summary>
/// The Articles' pay and the morale lines, pure in a member, the mode and the tunes. A member's
/// <see cref="CrewMember.Wage"/> is the asking wage, and the paid wage a part of it by mode. A share
/// is a fraction of each payment per member, a Greedy one's bigger. The captain draws neither,
/// and morale moves no captain. Every rate and line is a <see cref="CareerTunes"/> value.
/// </summary>
public static class Articles
{
    /// <summary>The weekly wage <paramref name="member"/> is paid under <paramref name="mode"/>, rounded to the dollar.</summary>
    public static int WageOf(CrewMember member, ArticlesMode mode, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(tunes);
        double share = mode switch
        {
            ArticlesMode.Shares => 0,
            ArticlesMode.Mixed => tunes.Crew.MixedWageShare,
            _ => 1,
        };
        return (int)Math.Round(member.Wage * share, MidpointRounding.AwayFromZero);
    }

    /// <summary>The fraction of each contract payment and salvage sale <paramref name="member"/> takes
    /// under <paramref name="mode"/>; 0 for the captain and under wages.</summary>
    public static double ShareOf(CrewMember member, ArticlesMode mode, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(tunes);
        double share = mode switch
        {
            ArticlesMode.Shares => tunes.Crew.SharesShare,
            ArticlesMode.Mixed => tunes.Crew.MixedShare,
            _ => 0,
        };
        return !Moves(member) ? 0 : share * (member.Traits.HasFlag(PilotTraits.Greedy) ? tunes.Crew.GreedyShareFactor : 1);
    }

    /// <summary>The points <paramref name="member"/>'s every skill flies lower by, from morale below
    /// <see cref="CrewTunes.LowMoraleLine"/>; 0 at or above it and for the captain.</summary>
    public static int SkillPenalty(CrewMember member, CareerTunes tunes) =>
        Moves(member) && member.Morale < tunes.Crew.LowMoraleLine ? tunes.Crew.LowMoraleSkillStep : 0;

    /// <summary>Whether <paramref name="member"/> leaves the crew at the next port, morale below
    /// <see cref="CrewTunes.LeaveMoraleLine"/>.</summary>
    public static bool Leaves(CrewMember member, CareerTunes tunes) => Moves(member) && member.Morale < tunes.Crew.LeaveMoraleLine;

    /// <summary>Whether <paramref name="member"/> counts toward a mutiny: morale below
    /// <see cref="CrewTunes.AngryMoraleLine"/>, and not Loyal, since a Loyal hand never joins one.</summary>
    public static bool Angry(CrewMember member, CareerTunes tunes) =>
        Moves(member) && !member.Traits.HasFlag(PilotTraits.Loyal) && member.Morale < tunes.Crew.AngryMoraleLine;

    /// <summary>The weekly chance <paramref name="member"/> takes a rival's or the law's pay: the tunes'
    /// chance at full morale, rising linearly to their chance at none. A Loyal hand and the captain never turn.</summary>
    public static double TraitorChance(CrewMember member, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        if (!Moves(member) || member.Traits.HasFlag(PilotTraits.Loyal))
        {
            return 0;
        }

        double fall = 1 - (member.Morale / (double)CrewMember.MaxMorale);
        return tunes.Crew.TraitorChanceAtFullMorale + ((tunes.Crew.TraitorChanceAtNoMorale - tunes.Crew.TraitorChanceAtFullMorale) * fall);
    }

    /// <summary>Whether <paramref name="job"/> breaks the code a Loyal hand holds (<see cref="CrewTunes.CodeBreakingJobs"/>).</summary>
    public static bool BreaksCode(CrewMember member, JobType job, CareerTunes tunes) =>
        Moves(member) && member.Traits.HasFlag(PilotTraits.Loyal) && tunes.Crew.CodeBreakingJobs.Contains(job);

    // Morale and pay move everyone aboard but the captain, whose hands are the player's.
    private static bool Moves(CrewMember member) => (member ?? throw new ArgumentNullException(nameof(member))).Role != CrewRole.Captain;
}
