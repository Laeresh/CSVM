using System.Collections.Generic;

namespace CSVM.Session.Career;

/// <summary>The heat and fame, the rivals, the factions' standing and the legends of <see cref="CareerTunes"/>, read as
/// <c>tunes.Heat</c>. What the career's numbers are and where they come from stands on that type.</summary>
public sealed record HeatTunes
{
    /// <summary>How many of the faction table's pirate gangs a career rolls as active rivals (<see cref="Rivals.Roll"/>),
    /// at most as many as there are. Provisional, the user to choose 3 or 4.</summary>
    public int RivalCount { get; init; } = 4;

    /// <summary>A rival's starting strength band, and the lieutenants it keeps under its leader. Provisional, the user to confirm.</summary>
    public (int Min, int Max) RivalStrength { get; init; } = (30, 60);

    public (int Min, int Max) RivalLieutenants { get; init; } = (2, 3);

    /// <summary>What a rival's strength gains in a week the gang left it alone, and loses in one it was beaten,
    /// within its bounds. Provisional, the user to confirm.</summary>
    public int RivalGrowth { get; init; } = 3;

    public int RivalShrink { get; init; } = 10;

    public int RivalMinStrength { get; init; } = 10;

    public int RivalMaxStrength { get; init; } = 100;

    /// <summary>A rival's chance a week to take an offer from a home-region board, per strength point. Provisional, the user to confirm.</summary>
    public double RivalTakeChancePerStrength { get; init; } = 0.01;

    /// <summary>The weeks a lost lieutenant's successor takes to join. Provisional, the user to confirm.</summary>
    public int RivalReplaceWeeks { get; init; } = 3;

    /// <summary>A rival's grudge gain for a contract flown against it, and in it per enemy downed and per prize
    /// taken. The last is per ace of it downed. Provisional, the user to confirm.</summary>
    public int RivalGrudgeFlown { get; init; } = 5;

    public int RivalGrudgePerDown { get; init; } = 2;

    public int RivalGrudgePerPrize { get; init; } = 5;

    public int RivalGrudgePerAce { get; init; } = 15;

    /// <summary>What each rival plane the gang downs takes off that rival's strength at once. Provisional, the user to confirm.</summary>
    public int RivalStrengthPerDown { get; init; } = 2;

    /// <summary>What each living ace adds to its rival's strength (<see cref="Rivals.StrengthOf"/>). Provisional, the user to confirm.</summary>
    public int RivalStrengthPerAce { get; init; } = 5;

    /// <summary>The strength under which a pirate gang is weak: it seeks a strong ally, and a pact against the gang breaks
    /// (<see cref="Rivals.Tick"/>). Provisional, the user to confirm.</summary>
    public int AllyWeakBelow { get; init; } = 50;

    /// <summary>The strength from which a pirate gang is strong: it shelters a weak one, or with a grudge allies against the
    /// gang. Provisional, the user to confirm.</summary>
    public int AllyStrongFrom { get; init; } = 70;

    /// <summary>The first week whose payday forms or breaks a pact, so a fresh career opens with none. Provisional, the user to confirm.</summary>
    public int AllyFromWeek { get; init; } = 4;

    /// <summary>The weeks an escaped ace is away, and the chance it comes back in a dearer airframe rather than
    /// with a skill point. Provisional, the user to confirm.</summary>
    public int AceReturnWeeks { get; init; } = 2;

    public double AceReturnPlaneChance { get; init; } = 0.5;

    /// <summary>How many times as likely the port's own nation is as the employer of a contract as any
    /// other faction it could be (<see cref="Factions.Assign"/>). Provisional, the user to confirm.</summary>
    public int HomeNationWeight { get; init; } = 4;

    /// <summary>How many times as likely a rival homed in the port's region is as a contract's target as any other enemy
    /// (<see cref="Factions.Assign"/>). A region's own gangs are met most there. Provisional.</summary>
    public int HomeGangWeight { get; init; } = 3;

    /// <summary>TUNE. F51: the share of a nation's offers of <see cref="Factions.RivalJobs"/> turned on one of its rival nations
    /// (<see cref="Factions.RivalStream"/>). Provisional, the user to confirm.</summary>
    public double RivalTargetChance { get; init; } = 0.3;

    /// <summary>TUNE. What a letter of marque's patron pays for an enemy plane brought down, by its standing tier, hated first.
    /// Provisional, the user to confirm.</summary>
    public IReadOnlyList<int> MarquePlaneBounties { get; init; } = new[] { 0, 0, 75, 100, 150, 200 };

    /// <summary>TUNE. How many planes' bounty an enemy zeppelin brought down pays. Provisional, the user to confirm.</summary>
    public int MarqueHullPlanes { get; init; } = 10;

    /// <summary>TUNE. The share of a tip's haul and of a captured zeppelin the patron's prize court keeps. Provisional, the user to confirm.</summary>
    public double MarqueCourtShare { get; init; } = 0.25;

    /// <summary>TUNE. The standing an attack on the patron costs, past the target's loss. Provisional, the user to confirm.</summary>
    public int MarqueBreachLoss { get; init; } = 30;

    /// <summary>TUNE. The commissions militia service asks for each term (<see cref="Service"/>). Provisional, the user to confirm.</summary>
    public int ServiceSorties { get; init; } = 2;

    /// <summary>TUNE. A term of militia service in days, whole weeks. Provisional, the user to confirm.</summary>
    public int ServiceDays { get; init; } = 28;

    /// <summary>TUNE. The share of the weekly wages and zeppelin upkeep militia service pays. Provisional, the user to confirm.</summary>
    public double ServiceShare { get; init; } = 0.5;

    /// <summary>TUNE. The patron's standing a term short of its sorties costs. Provisional, the user to confirm.</summary>
    public int ServiceMissLoss { get; init; } = 10;

    /// <summary>TUNE. The days before a faction offers a declined agreement again unasked. Provisional, the user to confirm.</summary>
    public int MarqueOfferDays { get; init; } = 56;

    /// <summary>What a met contract adds to its employer's standing (<see cref="Standing.Weigh"/>). Provisional, the user to confirm.</summary>
    public int StandingGain { get; init; } = 10;

    /// <summary>The most standing a tip brought home adds with the enemy of the target that hears of it, 0 the likeliest (<see cref="Standing.Weigh"/>).
    /// Provisional, the user to confirm.</summary>
    public int StandingHeardMax { get; init; } = 5;

    /// <summary>What a met contract takes off its target's standing, less than the gain so a balance can be kept.
    /// Provisional, the user to confirm.</summary>
    public int StandingTargetLoss { get; init; } = 6;

    /// <summary>What a failed contract takes off its employer's standing. Provisional, the user to confirm.</summary>
    public int StandingFailedLoss { get; init; } = 4;

    /// <summary>The lowest standing of tiers 1 to 4 (<see cref="Standing.Tier"/>): below -60 hated, below -25
    /// disliked, from 25 liked, from 60 trusted, from 85 honoured. Each per-tier row below has six values, hated first. Provisional, the user to confirm.</summary>
    public IReadOnlyList<int> StandingTierFloors { get; init; } = new[] { -60, -25, 25, 60, 85 };

    /// <summary>The fewest and most days bounty hunters stay off the gang's trail once they have met it.
    /// A sortie they flew in, or the trip event's hunters, starts it (<see cref="Notoriety.LoseTrail"/>). Provisional, the user to tune.</summary>
    public (int Min, int Max) HunterTrailDays { get; init; } = (7, 14);

    /// <summary>The heat each bounty hunter the gang downs takes off (<see cref="Heat.HunterRelief"/>). Provisional, the user to tune.</summary>
    public int HeatPerHunterDown { get; init; } = 3;

    /// <summary>The heat taken off on top once every bounty hunter flown is down, one at least by the gang. Provisional, the user to tune.</summary>
    public int HeatHuntersCleared { get; init; } = 15;

    /// <summary>The fame each team 3 plane the gang downs brings. Provisional, the user to confirm.</summary>
    public int FamePerThirdDown { get; init; } = 1;

    /// <summary>TUNE. The heat a won smuggling run draws on top of its broker work (<see cref="Heat.GainOf"/>). Provisional, the user to confirm.</summary>
    public int HeatSmuggleWon { get; init; } = 5;

    // A3: heat and fame (Heat). Every value is provisional, the user to confirm.

    /// <summary>The heat a flown contract draws from each source (<see cref="Heat.GainOf"/>). The sources are
    /// broker work, a target of kind nation, a job in <see cref="CivilianJobs"/> and each prize taken. Being
    /// seen adds too: a primary not met, the enemy left flying, and each enemy pilot who bailed out.</summary>
    public int HeatBrokerWork { get; init; } = 10;

    public int HeatNationTarget { get; init; } = 8;

    public int HeatCivilianJob { get; init; } = 5;

    public int HeatPerPrize { get; init; } = 5;

    public int HeatSeenFailed { get; init; } = 3;

    public int HeatPerWitness { get; init; } = 1;

    /// <summary>The jobs that attack civilian targets: a cargo raid robs merchants, as <see cref="CrewTunes.CodeBreakingJobs"/> holds.</summary>
    public IReadOnlyList<JobType> CivilianJobs { get; init; } = new[] { JobType.CargoRaid };

    /// <summary>The heat every payday takes off, whatever the week gained.</summary>
    public int HeatDecayPerWeek { get; init; } = 5;

    /// <summary>A lawful port's weekly fee per heat point from <see cref="Heat.FeeLine"/>: $500 at 25.</summary>
    public int LawFeePerHeat { get; init; } = 20;

    /// <summary>The hunters' ambush chance on a trip into the hunted region, rolled apart from the trip's own.</summary>
    public double HuntedAmbushChance { get; init; } = 0.25;

    /// <summary>The fame a met primary, an ace downed and each prize taken bring (<see cref="Heat.FameOf"/>).</summary>
    public int FamePerContract { get; init; } = 1;

    public int FamePerAce { get; init; } = 3;

    public int FamePerPrize { get; init; } = 2;

    /// <summary>The fame an exhibition brings with every danger zone flown, a share of it for a share flown. Provisional, the user to confirm.</summary>
    public int ExhibitionFame { get; init; } = 3;

    /// <summary>The chance per fame point that a board offer takes the higher of its two threat draws
    /// (<see cref="Heat.ReachesHigh"/>). The chance stops at its most, half the offers from 50 fame.</summary>
    public double FameBoardReachPerPoint { get; init; } = 0.01;

    public double FameBoardReachMax { get; init; } = 0.5;

    /// <summary>The fame per skill point a recruit's band is lifted (<see cref="Heat.RecruitLift"/>).</summary>
    public int FamePerRecruitPoint { get; init; } = 20;

    // PLAN-career-legends-coop A3: the Legends calendar (decision 2). Provisional, the user to confirm.

    /// <summary>Whether Legends acts open: off, no act starts and the skip never stops for one, though the calendar is saved.</summary>
    public bool LegendsOn { get; init; } = true;

    /// <summary>The week the first Legends act opens on, counted from 1 as the timeline heads it: its first day.</summary>
    public int LegendsFirstWeek { get; init; } = 4;

    /// <summary>The weeks between one Legends act's day and the next's, in <see cref="Legends.Shipped"/>'s order.</summary>
    public int LegendsWeeksApart { get; init; } = 6;

    /// <summary>The days before a Legends act's day its warning is due (<see cref="Legends.Warned"/>).</summary>
    public int LegendsWarningDays { get; init; } = 14;
}
