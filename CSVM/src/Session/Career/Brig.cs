using System;
using System.Collections.Generic;
using System.Linq;

namespace CSVM.Session.Career;

/// <summary>What a captive was aboard its prize: the prize's captain, a pilot, or one of its crew.</summary>
public enum CaptiveRank
{
    Crew,
    Pilot,
}

/// <summary>
/// One prisoner in the brig, held for ransom at any port (full-board decision 4). Its name is pure in
/// <see cref="Seed"/> on a dice stream of its own, from the rolled aces' names file, so only the seed
/// is saved. The ransom is fixed at the capture: the rank's price in the tunes times the contract's
/// skulls, so a later tune does not move it. Recruited or released, it leaves the brig (phase 5, A7). A captured
/// rival ace keeps its roster id, <see cref="Ace"/>, and its name, <see cref="AceName"/>. <see cref="Faction"/> is
/// the faction it flew for, null for one taken before factions. Its personnel file, <see cref="File"/>, goes along
/// into the crew.
/// </summary>
public sealed record Captive(
    ulong Seed, CaptiveRank Rank, int Ransom, int? Ace = null, string? AceName = null, string? Faction = null, PersonnelFile? File = null)
{
    /// <summary>The stream a captive's seed is drawn on, keyed by the day, the prize and the captive.</summary>
    public const string Stream = "captive";

    /// <summary>The stream its name is drawn on, keyed by its own seed.</summary>
    public const string NameStream = "captive-name";

    /// <summary>The stream a recruited captive is rolled on, keyed by its own seed.</summary>
    public const string RecruitStream = "captive-recruit";

    /// <summary>The name of a captive read with no names loaded.</summary>
    public const string Unnamed = "Prisoner";

    // The recruit dice's index for a crew captive's ground role, clear of CrewMember.Roll's draws.
    private const int RoleDraw = 8;

    /// <summary>Captive <paramref name="index"/> of prize <paramref name="prize"/> taken on
    /// <paramref name="day"/> from <paramref name="faction"/>. The first of each prize is its captain, a pilot; the rest are crew.</summary>
    public static Captive Roll(ulong careerSeed, int day, int prize, int index, int threat, CareerTunes tunes, string? faction = null)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        var rank = index == 0 ? CaptiveRank.Pilot : CaptiveRank.Crew;
        int price = rank == CaptiveRank.Pilot ? tunes.CaptivePilotRansom : tunes.CaptiveCrewRansom;
        return new Captive(CareerDice.For(careerSeed, Stream, day, prize, index).Next(0), rank, price * Math.Max(1, threat), Faction: faction);
    }

    /// <summary>The crew member the captive turns into, not yet enlisted, at <see cref="CareerTunes.CaptiveRecruitMorale"/>.
    /// A rival ace's roster entry <paramref name="ace"/> makes a pilot with its name, skills and traits plus
    /// <see cref="PilotTraits.RivalAce"/>, its gang as <see cref="CrewMember.Rival"/>. Otherwise a pilot captive rolls a
    /// pilot and a crew captive a ground hand of a role drawn from the seed. Either rolls in <see cref="CareerTunes.RecruitSkill"/>
    /// under the captive's name, pure in the seed.</summary>
    public CrewMember Recruit(RosterAce? ace, AceNames names, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(tunes);
        if (ace != null)
        {
            var pilot = new CrewMember(ace.Name, CrewRole.Pilot)
            {
                Traits = ace.Traits | PilotTraits.RivalAce,
                Rival = ace.Gang,
                Wage = tunes.WageFor(CrewRole.Pilot, ace.Skills.Average()),
                Morale = tunes.CaptiveRecruitMorale,
                MoraleCause = MoraleCause.Recruited,
                File = File,
            };
            pilot.SetSkills(ace.Stats ?? CrewMember.FromFour(ace.Skills));
            pilot.Hidden = ace.Hidden;
            return pilot;
        }

        var dice = CareerDice.For(Seed, RecruitStream);
        var role = Rank == CaptiveRank.Pilot ? CrewRole.Pilot : (CrewRole)dice.Range(RoleDraw, (int)CrewRole.Mechanic, (int)CrewRole.RadioOperator);
        string name = Name(names);
        var member = CrewMember.Roll(role, dice, tunes.RecruitSkill, tunes, name == Unnamed ? null : name);
        (member.Morale, member.MoraleCause, member.File) = (tunes.CaptiveRecruitMorale, MoraleCause.Recruited, File);
        return member;
    }

    /// <summary>The captive's name, "'Nickname' Surname" as an ace's, or <see cref="Unnamed"/> with no names.
    /// A rival ace's is its roster name.</summary>
    public string Name(AceNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (AceName != null)
        {
            return AceName;
        }

        if (names.Nicknames.Count == 0 || names.Surnames.Count == 0)
        {
            return Unnamed;
        }

        var dice = CareerDice.For(Seed, NameStream);
        return $"'{names.Nicknames[dice.Range(0, 0, names.Nicknames.Count - 1)]}' {names.Surnames[dice.Range(1, 0, names.Surnames.Count - 1)]}";
    }
}

/// <summary>What the debrief shows of a sortie's captives: those the brig took, pilots first, and
/// those released past its capacity.</summary>
public sealed record CaptiveOutcome(IReadOnlyList<Captive> Held, IReadOnlyList<Captive> Released);
