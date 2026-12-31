using System;
using System.Collections.Generic;

namespace CSVM.Session.Career;

/// <summary>The hands, their wages, morale, skills and traits, and the recruits of <see cref="CareerTunes"/>, read as
/// <c>tunes.Crew</c>. What the career's numbers are and where they come from stands on that type.</summary>
public sealed record CrewTunes
{
    /// <summary>A pilot's weekly wage at skill 0 and at skill 9, linear between on the mean of the
    /// four skills.</summary>
    public (int Min, int Max) PilotWages { get; init; } = (150, 900);

    /// <summary>A ground crew member's weekly wage at skill 0 and at skill 9, the same for each role.</summary>
    public (int Min, int Max) GroundCrewWages { get; init; } = (100, 400);

    /// <summary>The skill band the starting crew rolls each skill in.</summary>
    public (int Min, int Max) StartingSkill { get; init; } = (3, 4);

    /// <summary>The ground crew a new career starts with, beside the captain and one pilot per wingman plane.</summary>
    public IReadOnlyList<CrewRole> StartingGroundCrew { get; init; } = new[] { CrewRole.Mechanic };

    /// <summary>Candidates the port's recruit pool offers each week.</summary>
    public int RecruitPoolSize { get; init; } = 4;

    /// <summary>The chance a candidate is a pilot; the rest split evenly over the six ground roles.</summary>
    public double RecruitPilotShare { get; init; } = 0.5;

    /// <summary>The chance a recruited pilot has each trait, drawn in <see cref="PilotTraits"/>' order.</summary>
    public double RecruitTraitChance { get; init; } = 0.2;

    /// <summary>The most traits a recruited pilot comes with.</summary>
    public int RecruitMaxTraits { get; init; } = 2;

    /// <summary>The chance that a recruit on offer, a new rival ace or a captive is one of the player's own people
    /// (<see cref="Casting"/>). Provisional.</summary>
    public double ModPersonChance { get; init; } = 0.25;

    /// <summary>A Greedy recruit's asking wage over the band's, and their share over the Articles'.
    /// Provisional, the user to confirm.</summary>
    public double GreedyWageFactor { get; init; } = 1.25;

    public double GreedyShareFactor { get; init; } = 1.5;

    /// <summary>A hire's one-off fee in weeks of the recruit's asking wage, paid at once
    /// (<see cref="Hands.HireFee"/>). Provisional, the user to confirm.</summary>
    public double HireFeeWeeks { get; init; } = 2.0;

    /// <summary>The share of a new hire's wage step a raised skill adds to the pilot's asking wage
    /// (<see cref="Hands.RaiseSkill"/>). A trained pilot so asks less than a recruit of the same
    /// skills. Provisional, the user to confirm.</summary>
    public double RaiseWageShare { get; init; } = 0.5;

    /// <summary>The part of the asking wage the mixed Articles pay. Provisional, the user to confirm.</summary>
    public double MixedWageShare { get; init; } = 0.5;

    /// <summary>The fraction of each contract payment and salvage sale one member takes under shares,
    /// and under the mixed Articles. Provisional, the user to confirm.</summary>
    public double SharesShare { get; init; } = 0.06;

    public double MixedShare { get; init; } = 0.03;

    /// <summary>The morale a new member, and one read from a save without it, starts at. Above
    /// every line below, so a fresh crew flies at full skill. Provisional, the user to confirm.</summary>
    public int StartingMorale { get; init; } = 60;

    /// <summary>Morale gained by each member paid a wage at payday when cash covers the bill, and
    /// by each member a share was paid to. Provisional, the user to confirm.</summary>
    public int MoralePayMet { get; init; } = 2;

    /// <summary>TUNE. Under the Shares Articles a payday weighs what the crew was paid over the last <see cref="SharesWeeks"/> against its
    /// asking wages (<see cref="Hands.SharesAgainstWages"/>). Below the thin line morale falls, above the rich one it rises more.</summary>
    public double SharesThinLine { get; init; } = 0.7;

    public double SharesRichLine { get; init; } = 1.3;

    public int SharesWeeks { get; init; } = 4;

    public int MoraleThinShares { get; init; } = 8;

    public int MoraleRichShares { get; init; } = 3;

    /// <summary>TUNE. What a payday under way without a ration for everyone costs every member.</summary>
    public int MoraleShortRations { get; init; } = 8;

    /// <summary>Morale lost by each member paid a wage at a payday cash does not cover. Provisional, the user to confirm.</summary>
    public int MoraleUnpaid { get; init; } = 15;

    /// <summary>Morale gained by every member on a sortie whose primary is met. Provisional, the user to confirm.</summary>
    public int MoraleWin { get; init; } = 5;

    /// <summary>Morale lost by every member on a sortie whose primary fails, as much as <see cref="MoraleWin"/> gives (G86).
    /// Orchestrator default, open to the user.</summary>
    public int MoraleFailed { get; init; } = 5;

    /// <summary>Morale lost by every member on dropping a contract, the same as a failed one (G86). Orchestrator default, open to the user.</summary>
    public int MoraleAbandoned { get; init; } = 5;

    /// <summary>Morale lost by every member for each wingman shot down and alive, half of <see cref="MoraleDeath"/> (G86).
    /// Orchestrator default, open to the user.</summary>
    public int MoraleWingmanDown { get; init; } = 5;

    /// <summary>Morale gained at a payday after a week with no day on a trip. Provisional, the user to confirm.</summary>
    public int MoraleWeekInPort { get; init; } = 3;

    /// <summary>The morale each payday of a zeppelin whose gas cells are sound. Provisional, the user to confirm.</summary>
    public int MoraleWellKept { get; init; } = 1;

    /// <summary>Morale lost by every member left when one of the gang is killed. Provisional, the user to confirm.</summary>
    public int MoraleDeath { get; init; } = 10;

    /// <summary>A trip longer than these days costs every member <see cref="MoraleLongTrip"/>.
    /// Provisional, the user to confirm.</summary>
    public int LongTripDays { get; init; } = 4;

    public int MoraleLongTrip { get; init; } = 4;

    /// <summary>The jobs that break a Loyal hand's code, and the morale each one flown costs them:
    /// a cargo raid robs civilian merchants. Provisional, the user to confirm.</summary>
    public IReadOnlyList<JobType> CodeBreakingJobs { get; init; } = new[] { JobType.CargoRaid };

    public int MoraleCodeBroken { get; init; } = 10;

    /// <summary>Below this morale a wingman's every skill flies <see cref="LowMoraleSkillStep"/> lower.
    /// Provisional, the user to confirm.</summary>
    public int LowMoraleLine { get; init; } = 30;

    public int LowMoraleSkillStep { get; init; } = 1;

    /// <summary>Below this morale a member counts toward a mutiny, unless Loyal. Provisional, the user to confirm.</summary>
    public int AngryMoraleLine { get; init; } = 20;

    /// <summary>A mutiny brews when the angry members are at least this share of the crew past the
    /// captain, and at least <see cref="MutinyMinAngry"/>. Provisional, the user to confirm.</summary>
    public double MutinyAngryShare { get; init; } = 0.5;

    public int MutinyMinAngry { get; init; } = 2;

    /// <summary>Below this morale a member leaves the crew at the next port. Provisional, the user to confirm.</summary>
    public int LeaveMoraleLine { get; init; } = 10;

    /// <summary>A member's weekly chance of turning traitor at full morale and at none, linear
    /// between. Provisional, the user to confirm.</summary>
    public double TraitorChanceAtFullMorale { get; init; } = 0.002;

    public double TraitorChanceAtNoMorale { get; init; } = 0.05;

    /// <summary>A traitor wingman's chance of turning on a sortie flown, rolled per sortie. Provisional, the user to confirm.</summary>
    public double TraitorTurnChance { get; init; } = 0.5;

    /// <summary>A traitor mechanic's chance of damaging a gun of a flyable plane per contract accepted.
    /// Provisional, the user to confirm.</summary>
    public double SabotageChance { get; init; } = 0.25;

    /// <summary>A traitor ground hand's chance of tipping raiders off to a trip, and what one tip adds to
    /// the trip's ambush chance. Provisional, the user to confirm.</summary>
    public double TipOffChance { get; init; } = 0.5;

    public double TipOffAmbushRise { get; init; } = 0.25;

    /// <summary>The radio operator's chance per skill point of catching a sabotage or a tip-off before
    /// it is done. Provisional, the user to confirm.</summary>
    public double RadioCatchPerSkill { get; init; } = 0.07;

    /// <summary>Experience a pilot banks for each sortie flown, crashed or not, so a pilot who
    /// scores nothing still grows slowly.</summary>
    public int ExperiencePerSortie { get; init; } = 10;

    /// <summary>Experience a pilot banks for each kill, on top of the sortie's.</summary>
    public int ExperiencePerKill { get; init; } = 10;

    /// <summary>Experience a pilot's next level costs, indexed by the levels reached; the last entry
    /// prices every level past the list. Rising, so a starting pilot levels in a few sorties.
    /// Provisional, the user to confirm.</summary>
    public IReadOnlyList<int> LevelExperience { get; init; } = new[] { 30, 40, 60, 80, 110, 150, 200, 260 };

    /// <summary>Stat points each level gives, spent one at a time on the crew page. Provisional, the user to confirm.</summary>
    public int StatPointsPerLevel { get; init; } = 2;

    /// <summary>The band a pilot's hidden DareDevil, StunRecovery and Talker are rolled in, around the 5 the
    /// original's designers left Talker at nearly everywhere. Provisional, the user to confirm.</summary>
    public (int Min, int Max) HiddenStat { get; init; } = (3, 7);

    /// <summary>The Talker a pilot without hidden stats flies with, a rolled ace: the original designers' 5.</summary>
    public int PilotTalker { get; init; } = 5;

    /// <summary>A crashed pilot's odds of each hurt outcome after bailing out of a plane that lost
    /// less than <see cref="HeavyDamageShare"/> of its armour; the rest is unhurt. The chute makes it
    /// mostly a matter of the landing.</summary>
    public (double Wounded, double BadlyHurt, double Killed) BailedInjuryOdds { get; init; } = (0.20, 0.05, 0.01);

    /// <summary>The odds after bailing out of a plane shot to pieces: hit before the jump.</summary>
    public (double Wounded, double BadlyHurt, double Killed) BailedHeavyInjuryOdds { get; init; } = (0.30, 0.10, 0.02);

    /// <summary>The odds of riding a lightly damaged plane down, flown into the ground or a collision.</summary>
    public (double Wounded, double BadlyHurt, double Killed) RodeDownInjuryOdds { get; init; } = (0.35, 0.20, 0.10);

    /// <summary>The odds of riding a plane shot to pieces down, the worst way to fall.</summary>
    public (double Wounded, double BadlyHurt, double Killed) RodeDownHeavyInjuryOdds { get; init; } = (0.30, 0.30, 0.25);

    /// <summary>The share of its armour a plane lost in the sortie from which a crash counts as shot to
    /// pieces. The report's zone damage is the one measure of the plane's state at the crash.</summary>
    public double HeavyDamageShare { get; init; } = 0.5;

    /// <summary>Days a wounded member is out, before a surgeon.</summary>
    public (int Min, int Max) WoundedDays { get; init; } = (3, 7);

    /// <summary>Days a badly hurt member is out, before a surgeon: two to four weeks.</summary>
    public (int Min, int Max) BadlyHurtDays { get; init; } = (14, 28);

    /// <summary>The chance a badly hurt pilot loses one point of a random skill (wingmen-market decision 28).</summary>
    public double BadlyHurtSkillLossChance { get; init; } = 0.3;

    /// <summary>The share of a recovery the best surgeon aboard cuts per skill point, so a skill 9
    /// surgeon nearly halves it. With no surgeon the base days apply (wingmen-market decision 25).</summary>
    public double SurgeonCutPerSkill { get; init; } = 0.05;

    /// <summary>The share of a trip's days the best fit navigator cuts per skill point (zeppelin-travel decision 20).
    /// At skill 9 a trip takes 55 % of its days; travel rounds and keeps at least one.</summary>
    public double NavigatorDaysCutPerSkill { get; init; } = 0.05;

    /// <summary>The ambush chance the best fit navigator takes off per skill point, as a probability:
    /// one percentage point (zeppelin-travel decision 20).</summary>
    public double NavigatorAmbushCutPerSkill { get; init; } = 0.01;

    /// <summary>Whether a captain's Killed roll stands, set by <see cref="CareerTunes.For"/> under Ironman with pilot death on (phase 6
    /// decision 19); otherwise it lands badly hurt.</summary>
    public bool CaptainMortal { get; init; }

    /// <summary>The weekly wage of a <paramref name="role"/> at <paramref name="skill"/>, rounded to
    /// the dollar. The captain draws none.</summary>
    public int WageFor(CrewRole role, double skill)
    {
        if (role == CrewRole.Captain)
        {
            return 0;
        }

        var (min, max) = role == CrewRole.Pilot ? PilotWages : GroundCrewWages;
        return (int)Math.Round(min + ((max - min) * Math.Clamp(skill, 0, CrewMember.MaxSkill) / CrewMember.MaxSkill), MidpointRounding.AwayFromZero);
    }
}
