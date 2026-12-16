using System;
using System.Linq;

namespace CSVM.Session.Career;

/// <summary>
/// Heat's and fame's rules, pure in a contract, a sortie's result and the tunes. Heat is how wanted
/// the gang is, gang-wide from 0 to <see cref="Max"/>, and fame an open count. The career state holds
/// both, applying a sortie's gains at the debrief, and the law's fee and the decay at payday. The four
/// lines are the design's thresholds; every gain, rate and chance is a <see cref="CareerTunes"/> value.
/// Each draw here takes a stream of its own, so at heat 0 and fame 0 no board, recruit or ambush roll moves.
/// </summary>
public static class Heat
{
    public const int Max = 100;

    /// <summary>From this heat a lawful port charges a weekly fee to look away while the zeppelin is moored there.</summary>
    public const int FeeLine = 25;

    /// <summary>From this heat bounty hunters are out: a fact the third parties and the events read.</summary>
    public const int HuntersLine = 50;

    /// <summary>From this heat lawful ports refuse to moor the zeppelin, and the region of the last gain is hunted.</summary>
    public const int ClosedLine = 75;

    /// <summary>At this heat the law's hunt comes for the gang: a fact the hunt's base defence reads.</summary>
    public const int HuntLine = 100;

    /// <summary>The heat a flown <paramref name="contract"/> draws, each source once, cut by its No questions
    /// points (<see cref="Negotiation.HeatShare"/>). Broker work, a nation target, civilians, a smuggling run won, each prize,
    /// a failed primary and each enemy pilot who bailed out (a witness) add. A pirate gang target reports nothing to the law:
    /// it draws no prize, failure or witness heat, broker work only. A witness flies for a faction not a pirate gang, never a
    /// bounty hunter. A <paramref name="lawful"/> attack, under a letter of marque (<see cref="Marque.Hunts"/>), draws only broker's, pirate's and smuggling heat. A base defence draws none.</summary>
    public static int GainOf(Contract contract, SortieResult result, CareerTunes tunes, Factions factions, bool lawful = false)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(tunes);
        ArgumentNullException.ThrowIfNull(factions);
        if (contract.Job == JobType.Defence)
        {
            return 0;
        }

        var target = factions.Of(contract.TargetFaction)?.Kind;
        bool seen = !lawful && target != FactionKind.PirateGang;
        int gain = (contract.Employer is EmployerKind.Broker or EmployerKind.Pirate ? tunes.HeatBrokerWork : 0)
            + (!lawful && target == FactionKind.Nation ? tunes.HeatNationTarget : 0)
            + (!lawful && tunes.CivilianJobs.Contains(contract.Job) ? tunes.HeatCivilianJob : 0)
            + (contract.Job == JobType.Smuggling && result.PrimaryMet ? tunes.HeatSmuggleWon : 0)
            + (seen ? result.Prizes.Count * tunes.HeatPerPrize : 0)
            + (seen && !result.PrimaryMet ? tunes.HeatSeenFailed : 0)
            + (lawful ? 0 : result.EnemyDowns.Count(d => d.Bailed && !d.Hunter && factions.Of(d.Faction ?? contract.TargetFaction)?.Kind != FactionKind.PirateGang)
                * tunes.HeatPerWitness);
        return (int)Math.Round(gain * contract.Terms.HeatShare(tunes), MidpointRounding.AwayFromZero);
    }

    /// <summary>Whether flying <paramref name="contract"/> can draw heat from a source of its own (<see cref="GainOf"/>).
    /// Those are broker or pirate work, a civilian job, a smuggling run, and a target the law hears of. A lawful job against
    /// a pirate gang, and a base defence, draw none. A third party's witness is left out, since no contract names one.</summary>
    public static bool CanDraw(Contract contract, CareerTunes tunes, Factions factions, bool lawful = false)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(tunes);
        ArgumentNullException.ThrowIfNull(factions);
        return contract.Job != JobType.Defence && (contract.Employer is EmployerKind.Broker or EmployerKind.Pirate
            || contract.Job == JobType.Smuggling
            || (!lawful && (tunes.CivilianJobs.Contains(contract.Job) || factions.Of(contract.TargetFaction)?.Kind != FactionKind.PirateGang)));
    }

    /// <summary>The heat the bounty hunters downed take off, as a positive count. Each the gang downed takes off
    /// <see cref="CareerTunes.HeatPerHunterDown"/>. Every hunter flown down, one at least by the gang, takes off
    /// <see cref="CareerTunes.HeatHuntersCleared"/> more, whatever the contract's outcome. Unlike a gain, it ignores No questions.</summary>
    public static int HunterRelief(SortieResult result, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(tunes);
        int byGang = result.EnemyDowns.Count(d => d.Hunter && d.ByGang);
        bool cleared = byGang > 0 && result.EnemyDowns.Count(d => d.Hunter) >= result.HuntersFlown;
        return (byGang * tunes.HeatPerHunterDown) + (cleared ? tunes.HeatHuntersCleared : 0);
    }

    /// <summary>The fame a flown <paramref name="contract"/> brings: a met primary, an ace downed (a met
    /// bounty or duel, whose primary is the ace) and each prize taken. Each team 3 plane the gang downed adds (B11), and an exhibition its zones' share.</summary>
    public static int FameOf(Contract contract, SortieResult result, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(tunes);
        bool ace = result.PrimaryMet && contract.Job is JobType.Bounty or JobType.Duel;
        int show = contract.Job == JobType.Exhibition
            ? (int)Math.Round(tunes.ExhibitionFame * CareerTunes.ExhibitionPay(result), MidpointRounding.AwayFromZero) : 0;
        return (result.PrimaryMet ? tunes.FamePerContract : 0) + (ace ? tunes.FamePerAce : 0) + (result.Prizes.Count * tunes.FamePerPrize)
            + (result.EnemyDowns.Count(d => d.Third && d.ByGang) * tunes.FamePerThirdDown) + show;
    }

    /// <summary>Whether <paramref name="port"/> answers to the law: its owner is a faction of kind nation.</summary>
    public static bool Lawful(Port port, Factions factions) =>
        !(port ?? throw new ArgumentNullException(nameof(port))).Lawless && (factions ?? throw new ArgumentNullException(nameof(factions))).Of(port.Nation)?.Kind == FactionKind.Nation;

    /// <summary>The weekly fee a lawful port charges at <paramref name="heat"/>: <see cref="CareerTunes.LawFeePerHeat"/>
    /// a point from <see cref="FeeLine"/>, none below.</summary>
    public static int LawFee(int heat, CareerTunes tunes) => heat < FeeLine ? 0 : heat * tunes.LawFeePerHeat;

    /// <summary>Whether a board offer of <paramref name="fame"/> takes the higher of its two threat draws, at
    /// <see cref="CareerTunes.FameBoardReachPerPoint"/> a point up to <see cref="CareerTunes.FameBoardReachMax"/>.
    /// It draws on the port's <c>fame</c> stream by offer id; at fame 0 it draws nothing and is false.</summary>
    public static bool ReachesHigh(ulong portSeed, int offerId, int fame, CareerTunes tunes) =>
        fame > 0 && CareerDice.For(portSeed, "fame", offerId).Unit(0) < Math.Min(tunes.FameBoardReachMax, fame * tunes.FameBoardReachPerPoint);

    /// <summary>The skill points <paramref name="fame"/> lifts a recruit's band by, one per
    /// <see cref="CareerTunes.FamePerRecruitPoint"/>; the pool keeps the band within the top skill.</summary>
    public static int RecruitLift(int fame, CareerTunes tunes) => Math.Max(0, fame) / Math.Max(1, tunes.FamePerRecruitPoint);

    /// <summary>Whether the law's hunters ambush a trip leaving on <paramref name="day"/> for a port of the
    /// hunted region, at <see cref="CareerTunes.HuntedAmbushChance"/>. Its own <c>hunt-</c> stream, so the
    /// trip's ordinary ambush roll is unchanged.</summary>
    public static bool Hunted(ulong seed, int day, Port to, CareerTunes tunes) =>
        CareerDice.For(seed, "hunt-" + (to ?? throw new ArgumentNullException(nameof(to))).Id, day).Unit(0) < tunes.HuntedAmbushChance;
}
