using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;

namespace CSVM.Session.Career;

/// <summary>
/// Every economy number the career uses, in one place. The career is remake-only, so each value
/// is a tune for playtesting, not a decode; the design's starting figures are in
/// <c>docs/career-mode.md</c>, "Economy tunes". Prices of planes, guns, engines and armour are not
/// here: they are the decoded hangar economy's (<see cref="Flight.Hangar.HangarEconomy"/>). A record, so
/// <see cref="For"/> derives a career's tunes from its options with <c>with</c>.
/// </summary>
public sealed record CareerTunes
{
    /// <summary>Days between paydays.</summary>
    public const int DaysPerWeek = 7;

    /// <summary>A reveal that leaves nothing hidden, the radio room's top level.</summary>
    public const int RevealAll = int.MaxValue;

    /// <summary>The defaults the design starts from.</summary>
    public static CareerTunes Default { get; } = new();

    /// <summary>The defaults with every event switched off, for a test's career that must not be blocked by one
    /// it did not ask for. Every offer is <see cref="Paid"/> work. Tunes are not saved, so a loaded career runs on <see cref="Default"/> for its options.</summary>
    public static CareerTunes Quiet { get; } = (Default with { EventChances = new Dictionary<EventTrigger, double>(), Collectors = false }).Paid();

    /// <summary>Cash a new career starts with, in dollars.</summary>
    public int StartingCash { get; init; } = 6000;

    /// <summary>The moneylender's loan a new career starts owing.</summary>
    public int StartingDebt { get; init; } = 25000;

    /// <summary>The weekly instalment paid off the debt, capped at what is still owed.</summary>
    public int DebtInstalment { get; init; } = 1000;

    /// <summary>Interest added to the debt each payday, in percent of what is owed.</summary>
    public double WeeklyInterestPercent { get; init; } = 2.0;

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

    /// <summary>The band a recruit rolls each skill in, wider than the starting crew's so better and
    /// worse hands come along.</summary>
    public (int Min, int Max) RecruitSkill { get; init; } = (1, 7);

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

    /// <summary>The well-kept zeppelin's morale each payday: this with the gas cells sound, and the
    /// per-level gain for each crew quarters level above 1. Provisional, the user to confirm.</summary>
    public int MoraleWellKept { get; init; } = 1;

    public int MoralePerQuartersLevel { get; init; } = 1;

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

    /// <summary>The sortie second the turning wingman's radio warning is posted, and the seconds after it
    /// that the wingman breaks formation as an enemy. Provisional, the user to confirm.</summary>
    public float TraitorWarnSeconds { get; init; } = 40f;

    public float TraitorTurnGapSeconds { get; init; } = 5f;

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

    // B16: the event sorties. Every value is provisional, the user to confirm.

    /// <summary>The angry members a mutiny fight's deserters are, at most, each in a gang plane the captain does not keep.</summary>
    public int MutinyDeserters { get; init; } = 2;

    /// <summary>The sortie second a mutiny's deserters still flying get away with their planes.</summary>
    public float DeserterEscapeSeconds { get; init; } = 240f;

    /// <summary>A merchant defence's fee as a share of the low end of its threat's fee band.</summary>
    public double MerchantFeeShare { get; init; } = 1.0;

    /// <summary>The studio's pay for its camera plane kept flying to a met primary, as a share of the contract's fee.</summary>
    public double CameraPlaneFeeShare { get; init; } = 0.5;

    /// <summary>The stock airframe the studio's camera plane flies: the Autogyro, the slowest.</summary>
    public int CameraPlaneAirframe { get; init; } = 0;

    /// <summary>A pilot duel's morale for the opponent: when the captain downs them, and when they win.</summary>
    public int DuelBeatenMorale { get; init; } = -5;

    public int DuelWonMorale { get; init; } = 10;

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

    /// <summary>Rating points a Gunslinger adds to its DeadEye, the aim cone, so it hits more.</summary>
    public int GunslingerDeadEyeBonus { get; init; } = 2;

    /// <summary>Rating points a Gunslinger adds to its QuickDraw, the cone it opens fire in. It takes
    /// more oblique shots, so it spends more rounds and rolls its rockets more often.</summary>
    public int GunslingerQuickDrawBonus { get; init; } = 2;

    /// <summary>What a person's plane gains from a pilot rated 9 in every stat (<see cref="CareerSorties.BonusOf"/>). TUNE, felt
    /// at the controls.</summary>
    public PilotBonus FullPilotBonus { get; init; } = new()
    {
        Scatter = 0.5f,
        AimCatchup = 1.5f,
        FireRate = 1.15f,
        Turn = 1.10f,
        TopSpeed = 1.05f,
        HitShake = 0.5f,
        FlashSeconds = 0.5f,
        SonicSeconds = 0.5f,
        NitroSeconds = 1.3f,
        Injury = 0.7f,
        Dodge = 0.2f,
        StatusStep = 1,
    };

    /// <summary>The <see cref="PilotBonus.StatusStep"/> of each Sixth Sense rating from 0 to 9. TUNE.</summary>
    public IReadOnlyList<int> SixthSenseStatusSteps { get; init; } = new[] { 0, 0, 0, 0, 0, 50, 25, 10, 5, 1 };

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

    /// <summary>Seconds a wingman takes to obey a flight order at Talker 0 and at 9, linear between
    /// (wingmen-market decision 22). A quiet pilot takes seconds, a talker all but none.</summary>
    public (float AtZero, float AtNine) OrderDelaySeconds { get; init; } = (4f, 0.25f);

    /// <summary>Metres a Cover wingman strays from the captain to fight an attacker, at Talker 0
    /// and at 9, linear between. The first is the decoded escort's own break-off.</summary>
    public (float AtZero, float AtNine) CoverLeashMetres { get; init; } = (1200f, 400f);

    /// <summary>The share of its rocket wait a Use rockets wingman keeps: the wingman slot's 20 s
    /// between salvos falls to 5 s.</summary>
    public float RocketOrderRefireShare { get; init; } = 0.25f;

    /// <summary>TUNE. The zeppelin's weekly upkeep with every module at level 1, as a share of its class's shipyard price.</summary>
    public double ZeppelinUpkeepShare { get; init; } = 0.02;

    /// <summary>The upkeep each module level above 1 adds a week (zeppelin-travel decision 11).</summary>
    public int UpkeepPerModuleLevel { get; init; } = 150;

    /// <summary>TUNE. A plane's weekly upkeep as a share of its <see cref="PlaneInstance.WholeValue"/> (<see cref="UpkeepOf"/>).</summary>
    public double PlaneUpkeepShare { get; init; } = 0.01;

    /// <summary>A shipyard upgrade's price and days, index 0 for raising a module to level 2 and 1 for level 3.</summary>
    public IReadOnlyList<int> UpgradeCosts { get; init; } = new[] { 8000, 20000 };

    public IReadOnlyList<int> UpgradeDays { get; init; } = new[] { 5, 10 };

    /// <summary>The zeppelin class a career starts on and an older save reads as. The module rows are written for its
    /// reserve, lift and top speed. Another class scales the hangar deck's row by its reserve over this one's and the
    /// cargo hold's by its lift. The engines' days scale by this one's speed over its own. Provisional, the user to confirm.</summary>
    public string ZeppelinBaseClass { get; init; } = "echo";

    /// <summary>The shipyard's price of a zeppelin class by its size class. Provisional, the user to confirm.</summary>
    public IReadOnlyDictionary<string, int> ZeppelinClassPrices { get; init; } = new Dictionary<string, int>
    {
        ["Extra Small"] = 25000,
        ["Small"] = 40000,
        ["Average"] = 80000,
        ["Large"] = 150000,
        ["Extra Large"] = 250000,
    };

    /// <summary>TUNE. How many zeppelin classes a shipyard has for sale in a week.</summary>
    public int ShipyardClasses { get; init; } = 3;

    /// <summary>TUNE. The shipyard's price of strafe wires strung around the gang's hull, whatever its class.</summary>
    public int ZeppelinWiresPrice { get; init; } = 10000;

    /// <summary>The most planes the gang keeps per hangar deck level, and the most crew aboard per
    /// crew quarters level. Index 0 is level 1 (zeppelin-travel decision 12).</summary>
    public IReadOnlyList<int> HangarDeckCaps { get; init; } = new[] { 3, 5, 8 };

    public IReadOnlyList<int> CrewQuartersCaps { get; init; } = new[] { 6, 10, 16 };

    /// <summary>The machine shop's multiplier on the mechanics' daily hours per level; the port's crew is unaffected.</summary>
    public IReadOnlyList<double> MachineShopFactors { get; init; } = new[] { 1.0, 1.25, 1.5 };

    /// <summary>The gun deck's factor on the turrets' rate of fire per level, which the base defence applies.</summary>
    public IReadOnlyList<double> GunDeckFactors { get; init; } = new[] { 1.0, 1.35, 1.7 };

    /// <summary>The gas cells' factor on the gas bags' hp per level, which the base defence applies
    /// (zeppelin-travel decision 32). A 120 hp bag at x1.75 stands 210 hp, so it survives one torpedo's 200.</summary>
    public IReadOnlyList<double> GasCellsHullFactors { get; init; } = new[] { 1.0, 1.75, 1.75 };

    /// <summary>The gas cells' self-sealing per level in hp a second, 0 for none (zeppelin-travel decision 32). A
    /// damaged bag that has not burst regains hp up to its scaled maximum. Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> GasCellsSealRates { get; init; } = new[] { 0.0, 0.0, 10.0 };

    /// <summary>The quiet seconds after a bag's last hit before it seals. At 10 hp a second, a bag a
    /// torpedo left at 10 hp is above 200 again 24 s after the hit. A quicker pair still bursts it.
    /// Provisional, the user to confirm.</summary>
    public double GasCellsSealDelaySeconds { get; init; } = 5.0;

    /// <summary>The engines' factor on a trip's days, and on its fuel per day, per level.</summary>
    public IReadOnlyList<double> EngineDaysFactors { get; init; } = new[] { 1.0, 0.85, 0.7 };

    public IReadOnlyList<double> EngineFuelFactors { get; init; } = new[] { 1.0, 1.15, 1.3 };

    /// <summary>A contract's negotiation points per radio room level: 2, and 1 more per level above 1
    /// (full-board decision 2).</summary>
    public IReadOnlyList<int> RadioRoomNegotiationPoints { get; init; } = new[] { 2, 3, 4 };

    /// <summary>The share of the base fee one negotiated Fee point adds. Provisional, the user to confirm.</summary>
    public double NegotiatedFeeShare { get; init; } = 0.10;

    /// <summary>The salvage points one negotiated Salvage point adds, per skull of threat. Sold at once they fetch about what
    /// a Fee point adds at two skulls or more. Provisional, the user to confirm.</summary>
    public IReadOnlyList<int> NegotiatedSalvagePoints { get; init; } = new[] { 8, 10, 12, 18, 24 };

    /// <summary>The share of a sortie's stock fired and repairs one negotiated Expenses point has the
    /// employer pay, capped at all. Provisional, the user to confirm.</summary>
    public double NegotiatedExpensesShare { get; init; } = 0.25;

    /// <summary>How many of the latest sorties the contract page's Expenses estimate averages.</summary>
    public int ExpensesEstimateSorties { get; init; } = 5;

    /// <summary>The most hidden items the board reveals per radio room level: none, one, all (full-board
    /// decisions 6, 7). It takes a fit operator of <see cref="RadioOperatorFullSkill"/> or better.</summary>
    public IReadOnlyList<int> RadioRoomReveals { get; init; } = new[] { 0, 1, RevealAll };

    /// <summary>The radio operator's skill from which the room's whole reveal is reached (full-board decision 7).</summary>
    public int RadioOperatorFullSkill { get; init; } = 5;

    /// <summary>The hidden items an operator below <see cref="RadioOperatorFullSkill"/> reveals fewer
    /// than the room's reveal, never below none. Provisional, the user to confirm.</summary>
    public int WeakOperatorRevealCut { get; init; } = 1;

    /// <summary>The chance a contract flies another weather where its world ships one. That weather
    /// adds skulls of threat and a share of the base fee. Provisional, the user to confirm.</summary>
    public double WeatherChance { get; init; } = 0.30;

    public int WeatherThreatShift { get; init; } = 1;

    public double WeatherFeeShare { get; init; } = 0.15;

    /// <summary>TUNE. The share of the base fee a biome contract's rolled rain, storm or sandstorm adds on top of
    /// <see cref="WeatherFeeShare"/>, with no threat shift (<see cref="ContractModifiers.OverlayShare"/>).</summary>
    public double RainFeeShare { get; init; } = 0.05;

    public double StormFeeShare { get; init; } = 0.10;

    public double SandstormFeeShare { get; init; } = 0.10;

    /// <summary>The odds of each time a contract over a generated world rolls, summing to 1 (#493 decision 7). The list's
    /// order fixes which slice of the draw each time takes, so reordering it moves every contract's time.
    /// A rolled night adds <see cref="WeatherThreatShift"/> and <see cref="WeatherFeeShare"/>.</summary>
    public IReadOnlyList<(Mech3.BiomeProfile.SkyTime Time, double Chance)> TimeChances { get; init; } = new[]
    {
        (Mech3.BiomeProfile.SkyTime.Day, 0.4),
        (Mech3.BiomeProfile.SkyTime.Dawn, 0.2),
        (Mech3.BiomeProfile.SkyTime.Dusk, 0.2),
        (Mech3.BiomeProfile.SkyTime.Night, 0.2),
    };

    /// <summary>TUNE. The share of its range a pilot, turret or flak gun of either side notices a target at on a career night
    /// (<see cref="CareerDirector.SightOf"/>). The decoded ranges themselves never change.</summary>
    public float NightSight { get; init; } = 0.6f;

    /// <summary>TUNE. The share of its range an AI notices a target at in a career rain, storm or sandstorm. It applies when
    /// either is inside the weather (<see cref="CareerDirector.WeatherSightOf"/>) and multiplies with <see cref="NightSight"/>.</summary>
    public float RainSight { get; init; } = 0.8f;

    public float StormSight { get; init; } = 0.6f;

    public float SandstormSight { get; init; } = 0.5f;

    /// <summary>TUNE. The least share of its range an AI notices a target at when a night and a bad weather meet.</summary>
    public float MinSight { get; init; } = 0.4f;

    /// <summary>The chance a contract carries a hidden ambush, and the skulls it adds once revealed.
    /// Provisional, the user to confirm.</summary>
    public double ContractAmbushChance { get; init; } = 0.20;

    public int AmbushThreatShift { get; init; } = 1;

    /// <summary>What a warned target (<see cref="Contract.Warned"/>) adds to <see cref="ContractAmbushChance"/>, and the days a failed
    /// tip keeps it warned. Provisional, the user to confirm.</summary>
    public double WarnedAmbushChance { get; init; } = 0.5;

    public int WarnedDays { get; init; } = 28;

    /// <summary>How far, in metres, a flown ambush waits above the flight's start (B17). Provisional,
    /// the user to confirm.</summary>
    public float AmbushHeight { get; init; } = 400f;

    /// <summary>The most hidden bonus objectives a contract carries (full-board decision 6), the chance
    /// of each, and the share of the base fee each pays. Provisional, the user to confirm.</summary>
    public int MaxBonuses { get; init; } = 2;

    public double BonusChance { get; init; } = 0.40;

    public double BonusPayShare { get; init; } = 0.20;

    /// <summary>The seconds a finish-under-a-time bonus allows. Provisional, the user to confirm.</summary>
    public int BonusTimeSeconds { get; init; } = 300;

    /// <summary>The jobs each bonus suits; a kind not listed suits every job. No gasbag lost is the
    /// escort's and the client defence's (its hull holding); capture instead of destroy is prize capture's
    /// and cargo raid's. Each job appends itself as it lands. Provisional, the user to confirm.</summary>
    public IReadOnlyDictionary<BonusKind, IReadOnlyList<JobType>> BonusJobs { get; init; } = new Dictionary<BonusKind, IReadOnlyList<JobType>>
    {
        [BonusKind.NoTransportLost] = new[] { JobType.ClientDefence, JobType.Escort },
        [BonusKind.CaptureInsteadOfDestroy] = new[] { JobType.ZeppelinAssault },
        [BonusKind.HitRate] = new[] { JobType.Duel },
    };

    /// <summary>The share of the captain's cannon rounds a duel's hit-rate bonus asks to beat (full-board decision 15).</summary>
    public double DuelHitRate { get; init; } = 0.70;

    /// <summary>The most crates the cargo hold carries, and the most captives the brig holds, per
    /// level (full-board decisions 8, 4). The brig's row is provisional, the user to confirm.</summary>
    public IReadOnlyList<int> CargoHoldCaps { get; init; } = new[] { 4, 8, 14 };

    public IReadOnlyList<int> BrigCaps { get; init; } = new[] { 2, 4, 8 };

    /// <summary>One crate's base price by its goods (full-board decision 8). Provisional, the user to confirm.</summary>
    public IReadOnlyDictionary<GoodsKind, int> CrateBasePrices { get; init; } = new Dictionary<GoodsKind, int>
    {
        [GoodsKind.Fuel] = 150,
        [GoodsKind.Munitions] = 300,
        [GoodsKind.MachineParts] = 400,
        [GoodsKind.Liquor] = 500,
        [GoodsKind.Medicine] = 600,
        [GoodsKind.Valuables] = 1200,
        [GoodsKind.Grain] = 100,
        [GoodsKind.Cattle] = 250,
        [GoodsKind.Helium] = 450,
        [GoodsKind.Coal] = 120,
    };

    /// <summary>TUNE. The rations in one crate of each goods the crew can eat; a ration feeds one of the crew for a week. Both
    /// cost about 25 dollars a ration. The crew eats the first kind first.</summary>
    public IReadOnlyList<(GoodsKind Goods, int Rations)> CrateRations { get; init; } = new[] { (GoodsKind.Grain, 4), (GoodsKind.Cattle, 10) };

    /// <summary>TUNE. What a payday under way without a ration for everyone costs every member.</summary>
    public int MoraleShortRations { get; init; } = 8;

    /// <summary>What a port pays for its <see cref="Port.Dear"/> goods and for its <see cref="Port.Cheap"/> goods,
    /// times the base. Provisional, the user to confirm.</summary>
    public double CargoDearFactor { get; init; } = 1.3;

    public double CargoCheapFactor { get; init; } = 0.8;

    /// <summary>The share of a crate's base price it fetches sold at once at the debrief, the hold
    /// full. Provisional, the user to confirm.</summary>
    public double CrateAtOnceShare { get; init; } = 0.5;

    /// <summary>The most crates of each of its cheap goods a port stocks in a week (#465). It is the first hold level's cap,
    /// so a starting zeppelin can fill its hold with one good. Provisional, the user to confirm.</summary>
    public int MaxGoodsCrates { get; init; } = 4;

    /// <summary>A captured zeppelin's price per contract skull, and the share of it its ransom pays.
    /// Provisional, the user to confirm.</summary>
    public int ZeppelinPrizePerThreat { get; init; } = 15000;

    public double ZeppelinRansomShare { get; init; } = 0.6;

    /// <summary>TUNE. The share of its class's price the old hull sells for when the gang keeps a captured zeppelin.</summary>
    public double OldHullSaleShare { get; init; } = 0.5;

    /// <summary>TUNE. The standing a kept zeppelin's owner loses, and the heat it draws: a stolen hull is easy to know.</summary>
    public int KeptZeppelinStanding { get; init; } = 20;

    public int HeatKeptZeppelin { get; init; } = 50;

    /// <summary>The chance a captured transport's cargo is a fitted plane (full-board decision 3).</summary>
    public double FittedPlaneChance { get; init; } = 0.05;

    /// <summary>A captive's ransom per contract skull: a prize's crew, and its captain, a pilot
    /// (full-board decision 4). Provisional, the user to confirm.</summary>
    public int CaptiveCrewRansom { get; init; } = 500;

    public int CaptivePilotRansom { get; init; } = 2000;

    /// <summary>A rolled ace's four skills, each drawn in this band (full-board decision 9), the chance
    /// it holds a trait, and that trait. Provisional, the user to confirm.</summary>
    public (int Min, int Max) AceSkill { get; init; } = (7, 9);

    public double AceTraitChance { get; init; } = 0.5;

    public PilotTraits AceTrait { get; init; } = PilotTraits.Gunslinger;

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

    /// <summary>The chance a contract against a gang's planes brings its ally's flight in, on the enemy team. Provisional, the user to confirm.</summary>
    public double AllyJoinChance { get; init; } = 0.5;

    /// <summary>How far beyond the sortie's centre, away from the flight's start, an ally's flight comes in: past the
    /// pirate hunters' <see cref="StartDistance"/>. Provisional, the user to confirm.</summary>
    public float AllyDistance { get; init; } = 4000f;

    /// <summary>The weeks an escaped ace is away, and the chance it comes back in a dearer airframe rather than
    /// with a skill point. Provisional, the user to confirm.</summary>
    public int AceReturnWeeks { get; init; } = 2;

    public double AceReturnPlaneChance { get; init; } = 0.5;

    /// <summary>A captured rival ace's ransom over a captured pilot's. Provisional, the user to confirm.</summary>
    public int AceRansomFactor { get; init; } = 3;

    /// <summary>A recruited captive's starting morale, below <see cref="LowMoraleLine"/> so a turned prisoner flies a step
    /// lower until it settles in. Provisional, the user to confirm.</summary>
    public int CaptiveRecruitMorale { get; init; } = 25;

    /// <summary>A rival's grudge gain when the gang recruits its captured ace. Provisional, the user to confirm.</summary>
    public int CaptiveRecruitGrudge { get; init; } = 10;

    /// <summary>A released captive's standing gain with its faction and the gang's fame gain, and a released rival ace's
    /// grudge cut off its gang. Provisional, the user to confirm.</summary>
    public int CaptiveReleaseStanding { get; init; } = 5;

    public int CaptiveReleaseFame { get; init; } = 1;

    public int CaptiveReleaseGrudgeCut { get; init; } = 15;

    /// <summary>The factor on a trip's days while the gas cells are wrecked: half speed (zeppelin-travel decision 17).</summary>
    public double WreckedCellsDaysFactor { get; init; } = 2.0;

    /// <summary>The shipyard's price and days to mend wrecked gas cells. The mechanic charges the
    /// in-house share of the price when done.</summary>
    public int GasCellsRepairCost { get; init; } = 3000;

    public int GasCellsRepairDays { get; init; } = 3;

    /// <summary>Work hours mending wrecked gas cells takes the mechanic, a job in the queue.</summary>
    public int GasCellsShopHours { get; init; } = 24;

    /// <summary>Airframe ids of the planes a new career starts with: two stock Devastators.</summary>
    public IReadOnlyList<int> StartingAirframes { get; init; } = new[] { 5, 5 };

    /// <summary>The share of each armour zone a starting plane has lost, so the gang starts worn.</summary>
    public double StartingWear { get; init; } = 0.25;

    /// <summary>Dollars per armour unit restored. The hangar sells new armour at four dollars a unit.</summary>
    public int RepairCostPerUnit { get; init; } = 5;

    /// <summary>A damaged part's repair as a share of its hangar price.</summary>
    public double PartRepairShare { get; init; } = 0.5;

    /// <summary>Work hours a mechanic puts in a day at skill 0 and at skill 9, linear between
    /// (wingmen-market decision 26). A starting mechanic (3 to 4) mends a starter's starting wear in one day.</summary>
    public (int AtZero, int AtNine) MechanicHours { get; init; } = (6, 15);

    /// <summary>Armour units restored in a work hour, a zone's fix rounded up to whole hours.</summary>
    public int ArmourUnitsPerHour { get; init; } = 3;

    /// <summary>Work hours a damaged gun takes the mechanic.</summary>
    public int GunFixHours { get; init; } = 3;

    /// <summary>Work hours a damaged engine takes the mechanic.</summary>
    public int EngineFixHours { get; init; } = 8;

    /// <summary>A refit's hours for an engine or gun that replaces another, as a multiple of fitting
    /// it into an empty slot, rounded up. The old part comes out first.</summary>
    public double RefitSwapFactor { get; init; } = 1.5;

    /// <summary>A refit's hours for taking a part or armour off without fitting another, as a share
    /// of fitting it, rounded up.</summary>
    public double RefitRemoveShare { get; init; } = 0.5;

    /// <summary>Work hours each hardpoint added or taken off in a refit takes.</summary>
    public int HardpointHours { get; init; } = 2;

    /// <summary>Work hours a day the port's crew puts into the queue while moored with no fit mechanic
    /// aboard (zeppelin-travel decision 27). On a trip nobody works it.</summary>
    public int YardHoursPerDay { get; init; } = 12;

    /// <summary>The factor on the mechanics' daily hours while moored at a port without a shipyard,
    /// for its better facilities (zeppelin-travel decision 27). On a trip it is 1.</summary>
    public double PortWorkFactor { get; init; } = 1.5;

    /// <summary>The factor on the mechanics' daily hours while moored at a shipyard port.</summary>
    public double ShipyardWorkFactor { get; init; } = 2.0;

    /// <summary>The share of the yard's price an in-house fix costs: the gang pays its own hands.</summary>
    public double InHouseRepairShare { get; init; } = 0.75;

    /// <summary>The share of any repair price a plane pays whose last pilot is Careful (wingmen-market decision 2).</summary>
    public double CarefulRepairShare { get; init; } = 0.8;

    /// <summary>The share of every buy price the best fit quartermaster takes off per skill point.
    /// At skill 9 the gang buys at 82 % of the catalogue.</summary>
    public double QuartermasterBuyCutPerSkill { get; init; } = 0.02;

    /// <summary>The share the best fit quartermaster adds to every sell price per skill point. At
    /// skill 9 the port's 40 % becomes 49 %, still well under any buy.</summary>
    public double QuartermasterSellRisePerSkill { get; init; } = 0.025;

    /// <summary>The share of a trip's days the best fit navigator cuts per skill point (zeppelin-travel decision 20).
    /// At skill 9 a trip takes 55 % of its days; travel rounds and keeps at least one.</summary>
    public double NavigatorDaysCutPerSkill { get; init; } = 0.05;

    /// <summary>The ambush chance the best fit navigator takes off per skill point, as a probability:
    /// one percentage point (zeppelin-travel decision 20).</summary>
    public double NavigatorAmbushCutPerSkill { get; init; } = 0.01;

    /// <summary>Great-circle km the zeppelin covers in a trip's day, before the engines' and navigator's
    /// factors (zeppelin-travel decision 7).</summary>
    public int KmPerTravelDay { get; init; } = 800;

    /// <summary>The fewest and most days a trip takes before those factors, so the long Hawaii leg stays a week's journey.</summary>
    public (int Min, int Max) TravelDays { get; init; } = (1, 6);

    /// <summary>Fuel a trip's day costs at engines level 1, charged once at departure.</summary>
    public int FuelPerDay { get; init; } = 200;

    /// <summary>A trip's ambush chance to a threat floor 1 region, half zeppelin-travel decision 16's 15 % (#502).</summary>
    public double AmbushChance { get; init; } = 0.075;

    /// <summary>The ambush chance each threat floor point above 1 adds, so a trip to Manhattan's floor 3 runs 12.5 %.</summary>
    public double AmbushChancePerThreatFloor { get; init; } = 0.025;

    /// <summary>TUNE. The ambush chance each pirate gang at or below <see cref="AmbushHostileTier"/> adds (#502), so all four
    /// hostile lift a floor 1 trip to 27.5 %. Orchestrator default, open to the user.</summary>
    public double AmbushChancePerHostileGang { get; init; } = 0.05;

    /// <summary>TUNE. The highest <see cref="Standing.Tier"/> a pirate gang counts as hostile at: 1, disliked (below -25) or
    /// hated. Orchestrator default, open to the user.</summary>
    public int AmbushHostileTier { get; init; } = 1;

    /// <summary>The days after a trip's raiders ambush it in which no other trip's raiders roll (#502). The law's hunters roll regardless.</summary>
    public int AmbushCooldownDays { get; init; } = 14;

    /// <summary>Contracts the port's board holds at most.</summary>
    public int BoardSize { get; init; } = 5;

    /// <summary>TUNE. The chance an own offer brings a contract of a generated world's port in its region after it. None comes
    /// while <see cref="ContractBoard.MaxNeighbourOffers"/> stand. About 1 offer in 6 (PLAN-generated-worlds decision 27).</summary>
    public double NeighbourGeneratedChance { get; init; } = 0.25;

    /// <summary>TUNE. The share of generated contracts that fly their biome's coastal world (PLAN-generated-worlds decision 28).</summary>
    public double GeneratedCoastShare { get; init; } = 1.0 / 3.0;

    /// <summary>The lowest threat rating each region's boards offer, rising toward Manhattan (decision
    /// 8); every board offers up to 5.</summary>
    public IReadOnlyDictionary<CareerRegion, int> ThreatFloors { get; init; } = new Dictionary<CareerRegion, int>
    {
        [CareerRegion.Hawaii] = 1,
        [CareerRegion.Northwest] = 1,
        [CareerRegion.Hollywood] = 2,
        [CareerRegion.Colorado] = 2,
        [CareerRegion.Manhattan] = 3,
    };

    /// <summary>Shortest and longest offer, in days, before a contract expires.</summary>
    public int MinExpiryDays { get; init; } = 3;

    public int MaxExpiryDays { get; init; } = 7;

    /// <summary>How many times as likely the port's own nation is as the employer of a contract as any
    /// other faction it could be (<see cref="Factions.Assign"/>). Provisional, the user to confirm.</summary>
    public int HomeNationWeight { get; init; } = 4;

    /// <summary>How many times as likely a rival homed in the port's region is as a contract's target as any other enemy
    /// (<see cref="Factions.Assign"/>). A region's own gangs are met most there. Provisional.</summary>
    public int HomeGangWeight { get; init; } = 3;

    /// <summary>TUNE. #478: the share of the board's offers of a pirate gang's job a pirate gang hires for
    /// (<see cref="ContractBoard.PirateStream"/>). A militia or broker offer still draws gangs too. Provisional, the user to confirm.</summary>
    public double PirateEmployerChance { get; init; } = 0.25;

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

    /// <summary>TUNE. The share of a board's offers that are paid commissions, by the employer's standing tier, hated first.
    /// The rest are tips (<see cref="Contract.Tip"/>). Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> CommissionShares { get; init; } = new[] { 0.0, 0.0, 0.25, 0.35, 0.45, 0.6 };

    /// <summary>TUNE. The fewest and most skulls of a commission, by the employer's standing tier, hated first: trust brings the dangerous
    /// work. Null leaves them to the port's region (<see cref="ThreatFloors"/>), as a tip's are. Provisional, the user to confirm.</summary>
    public IReadOnlyList<(int Min, int Max)>? CommissionThreats { get; init; } = new[] { (1, 2), (1, 2), (1, 2), (2, 3), (3, 4), (4, 5) };

    /// <summary>TUNE. A tip's haul over the fee its job would pay (<see cref="Contract.Haul"/>). The crates, the hull and the captives come on top.
    /// Provisional, the user to confirm.</summary>
    public double HaulFactor { get; init; } = 1.0;

    /// <summary>TUNE. The chance a tip on a hull or a train carries a <see cref="Treasure"/> instead of cash, by skulls from 1.
    /// Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> TreasureChances { get; init; } = new[] { 0.02, 0.05, 0.1, 0.15, 0.25 };

    /// <summary>What a treasure is worth (<see cref="Treasure.Roll"/>), the user's 15 to 30 thousand dollars.</summary>
    public (int Min, int Max) TreasureValue { get; init; } = (15_000, 30_000);

    /// <summary>TUNE. What a buyer offers for a treasure, as a share of its value. Provisional, the user to confirm.</summary>
    public (double Min, double Max) TreasureOffer { get; init; } = (0.8, 1.25);

    /// <summary>TUNE. The chance a broker in port has found a buyer for a treasure aboard, on an arrival and on a payday
    /// (<see cref="Spoils.FindBuyer"/>). Provisional, the user to confirm.</summary>
    public double TreasureBuyerChance { get; init; } = 0.5;

    /// <summary>TUNE. The days before another buyer asks for a treasure the captain kept. Provisional, the user to confirm.</summary>
    public int TreasureAskDays { get; init; } = 56;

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

    /// <summary>Negotiation points the employer's tier adds to the radio room's, never below none. Provisional, the user to confirm.</summary>
    public IReadOnlyList<int> StandingNegotiationPoints { get; init; } = new[] { -2, -1, 0, 1, 2, 2 };

    /// <summary>The factor on an offer's fee by its employer's tier: a disliked faction still offers work, for less, and a trusting one pays more.
    /// Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> StandingFeeFactors { get; init; } = new[] { 0.7, 0.85, 1.0, 1.0, 1.15, 1.3 };

    /// <summary>The factor on every buy price by the moored port owner's tier. Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> StandingPriceFactors { get; init; } = new[] { 1.2, 1.2, 1.0, 0.9, 0.9, 0.9 };

    /// <summary>The factor on a port shelf's and market's weekly stock by its owner's tier. Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> StandingStockFactors { get; init; } = new[] { 1.0, 1.0, 1.0, 1.5, 1.5, 1.5 };

    /// <summary>A port whose owner's standing is below this refuses the zeppelin a mooring. Provisional, the user to confirm.</summary>
    public int MooringRefusedBelow { get; init; } = -50;

    /// <summary>The chance a trusted employer's offer brings a support flight (<see cref="Contract.Support"/>). Provisional, the user to confirm.</summary>
    public double SupportFlightChance { get; init; } = 0.25;

    /// <summary>B11: the chance bounty hunters join a sortie at heat <see cref="Heat.HuntersLine"/>, rising evenly to
    /// <see cref="HunterChanceAtMax"/> at <see cref="Heat.Max"/>. None while they have lost the trail. Provisional, the user to tune.</summary>
    public double HunterChanceAtLine { get; init; } = 0.10;

    /// <summary>The chance bounty hunters join a sortie at <see cref="Heat.Max"/>. Provisional, the user to tune.</summary>
    public double HunterChanceAtMax { get; init; } = 0.25;

    /// <summary>The fewest and most days bounty hunters stay off the gang's trail once they have met it.
    /// A sortie they flew in, or the trip event's hunters, starts it (<see cref="Notoriety.LoseTrail"/>). Provisional, the user to tune.</summary>
    public (int Min, int Max) HunterTrailDays { get; init; } = (7, 14);

    /// <summary>The heat each bounty hunter the gang downs takes off (<see cref="Heat.HunterRelief"/>). Provisional, the user to tune.</summary>
    public int HeatPerHunterDown { get; init; } = 3;

    /// <summary>The heat taken off on top once every bounty hunter flown is down, one at least by the gang. Provisional, the user to tune.</summary>
    public int HeatHuntersCleared { get; init; } = 15;

    /// <summary>The chance hunters after a pirate gang target join on the gang's side, once its fame reaches
    /// <see cref="PirateHunterFame"/>. Provisional, the user to confirm.</summary>
    public double PirateHunterChance { get; init; } = 0.2;

    /// <summary>The fame from which hunters after a pirate gang seek the gang out. Provisional, the user to confirm.</summary>
    public int PirateHunterFame { get; init; } = 10;

    /// <summary>From this grudge a rival whose home is the contract's region may fly in as team 3, at a chance of its
    /// grudge over <see cref="Rival.MaxGrudge"/>. Provisional, the user to confirm.</summary>
    public int RivalGrudgeLine { get; init; } = 50;

    /// <summary>The share of the contract's opposition budget each third party is bought with, in <see cref="ThirdParty"/>
    /// order. Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> ThirdBudgetShares { get; init; } = new[] { 0.5, 0.5, 0.75, 0.5, 0.5 };

    /// <summary>The seconds into a sortie each third party joins, in <see cref="ThirdParty"/> order; 0 is at the start.
    /// Provisional, the user to confirm.</summary>
    public IReadOnlyList<float> ThirdArrivalSeconds { get; init; } = new[] { 60f, 45f, 90f, 0f, 60f };

    /// <summary>The fame each team 3 plane the gang downs brings. Provisional, the user to confirm.</summary>
    public int FamePerThirdDown { get; init; } = 1;

    /// <summary>B13: the chance any offer a double-cross suits hides one (<see cref="ContractModifiers.Crosses"/>).
    /// Provisional, the user to confirm.</summary>
    public double DoubleCrossChance { get; init; } = 0.03;

    /// <summary>The chance a broker's offer adds to <see cref="DoubleCrossChance"/>. Provisional, the user to confirm.</summary>
    public double DoubleCrossBrokerChance { get; init; } = 0.1;

    /// <summary>The chance the employer's standing tier adds to <see cref="DoubleCrossChance"/>, hated first.
    /// Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> DoubleCrossTierChances { get; init; } = new[] { 0.2, 0.1, 0.0, 0.0, 0.0, 0.0 };

    /// <summary>The sorties a captain flies before any employer may double-cross the gang (<see cref="Jobs.AsFlown"/>).</summary>
    public int DoubleCrossGraceSorties { get; init; } = 3;

    /// <summary>The share of the contract's opposition budget the employer's flight is bought with. Provisional, the user to confirm.</summary>
    public double DoubleCrossBudgetShare { get; init; } = 0.5;

    /// <summary>What a double-cross takes off the employer's standing, in place of the met contract's
    /// <see cref="StandingGain"/>. Provisional, the user to confirm.</summary>
    public int DoubleCrossStandingLoss { get; init; } = 15;

    /// <summary>The seconds after the employer's flight turns on a far sortie that the captain, still flying, is
    /// counted home, the fight left unfinished. Provisional, the user to confirm.</summary>
    public float DoubleCrossEscapeSeconds { get; init; } = 90f;

    /// <summary>Fee band per threat rating, index 0 for one skull: the lowest and highest fee. Set
    /// against the simulated economy's curve (<c>CareerSimulationTests</c>).</summary>
    public IReadOnlyList<(int Min, int Max)> FeeBands { get; init; } = new[]
    {
        (1100, 1900), (2200, 3800), (3700, 6000), (5600, 9000), (7500, 12000),
    };

    /// <summary>The base price of a hundred rounds per calibre, index 0 for .30 through 4 for .70,
    /// which each specialist kind multiplies.</summary>
    public IReadOnlyList<int> RoundPricePer100 { get; init; } = new[] { 8, 10, 12, 14, 16 };

    /// <summary>Price multiplier of each specialist kind over the base. Slug is never sold: every
    /// gun carries it without limit, so a gang with no cash can still arm its planes.</summary>
    public IReadOnlyDictionary<AmmoKind, int> KindPriceFactor { get; init; } = new Dictionary<AmmoKind, int>
    {
        [AmmoKind.DumDum] = 2,
        [AmmoKind.ArmourPiercing] = 3,
        [AmmoKind.Magnesium] = 3,
    };

    /// <summary>TUNE. Most packages of one specialist kind and calibre a shelf stocks in a week (<see cref="PortShelf.RoundsPerPackage"/>).</summary>
    public int MaxRoundPackages { get; init; } = 3;

    /// <summary>Price of one rocket by <c>wep_*</c> id; an id not listed costs <see cref="DefaultRocketPrice"/>.
    /// The keys are the ids the shelf stocks: the Ammo Selection dropdown's and the career's glidebomb
    /// <c>wep_25</c>, last so no rocket's weekly draw moves. No pylon takes the incendiary <c>wep_04</c>.
    /// TUNE: the bomb's price, above the dearest rocket's.</summary>
    public IReadOnlyDictionary<string, int> RocketPrices { get; init; } = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["wep_05"] = 90,
        ["wep_06"] = 60,
        ["wep_07"] = 70,
        ["wep_08"] = 120,
        ["wep_09"] = 100,
        ["wep_10"] = 150,
        ["wep_11"] = 200,
        ["wep_12"] = 140,
        ["wep_13"] = 40,
        ["wep_14"] = 250,
        ["wep_15"] = 50,
        [Flight.Weapons.WeaponDefs.GlidebombId] = 300,
    };

    public int DefaultRocketPrice { get; init; } = 100;

    /// <summary>The rockets in one rack of each <c>wep_*</c> id, the package the shelf sells. Each is the weapon's
    /// <c>CLUSTER_SIZE</c>, what one pylon carries (<c>docs/formats/weapons.md</c>). Kept here so the shelf's weekly roll
    /// needs no game data; a data test holds each to the shipped weapon. An id not listed racks one.</summary>
    public IReadOnlyDictionary<string, int> RocketRacks { get; init; } = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["wep_05"] = 4,
        ["wep_06"] = 3,
        ["wep_07"] = 4,
        ["wep_08"] = 2,
        ["wep_09"] = 2,
        ["wep_10"] = 4,
        ["wep_11"] = 4,
        ["wep_12"] = 2,
        ["wep_13"] = 6,
        ["wep_14"] = 1,
        ["wep_15"] = 2,
        [Flight.Weapons.WeaponDefs.GlidebombId] = 1,
    };

    /// <summary>TUNE. Most racks of one rocket id a shelf stocks in a week.</summary>
    public int MaxRocketRacks { get; init; } = 3;

    /// <summary>Bare airframes the market rolls each week, each drawn by the catalogue's
    /// availability, so a week may offer two of one type.</summary>
    public int MarketAirframes { get; init; } = 3;

    /// <summary>TUNE. The chance each of the week's airframes is offered used (<see cref="UsedOffer"/>) rather
    /// than new in its stock fit (#445).</summary>
    public double UsedPlaneShare { get; init; } = 0.5;

    /// <summary>TUNE. The least a used plane sells for, as a share of the same type's new price (#445). A wreck
    /// whose repair quote passes its value still costs this.</summary>
    public double UsedPlaneFloor { get; init; } = 0.25;

    /// <summary>The trader's markup on every plane a port sells, a whole percent drawn per port per week between these
    /// two, both included (#503).</summary>
    public int PlaneMarkupMin { get; init; } = 20;

    /// <summary>The top of <see cref="PlaneMarkupMin"/>'s band.</summary>
    public int PlaneMarkupMax { get; init; } = 40;

    /// <summary>Most guns of one calibre the market stocks in a week, counted by the barrel.</summary>
    public int MaxMarketGuns { get; init; } = 4;

    /// <summary>Engines the market rolls each week, each of a random size and id.</summary>
    public int MarketEngines { get; init; } = 4;

    /// <summary>The share of the catalogue price the port pays for anything the gang sells (decision
    /// 16). A broker pays more for a part it seeks.</summary>
    public double SellRate { get; init; } = 0.4;

    /// <summary>TUNE. The share of the catalogue price a broker pays for the parts it seeks that week (<see cref="PartOrder"/>), in
    /// place of <see cref="SellRate"/>. Provisional, the user to confirm.</summary>
    public double BrokerOrderRate { get; init; } = 0.8;

    /// <summary>TUNE. How many guns a broker's order asks for, both ends included. Provisional, the user to confirm.</summary>
    public (int Min, int Max) BrokerOrderGuns { get; init; } = (1, 3);

    /// <summary>TUNE. What a filled order, a treasure sold, a bought tip brought home or a met commission adds to the standing of the
    /// broker behind it. Provisional, the user to confirm.</summary>
    public int BrokerTrust { get; init; } = 3;

    /// <summary>TUNE. How many tips a broker sells a week, one at its port and one travelling. Provisional, the user to confirm.</summary>
    public (int Fixed, int Travelling) BrokerTips { get; init; } = (1, 2);

    /// <summary>TUNE. What a broker's tip costs, as a share of its haul's worth. Provisional, the user to confirm.</summary>
    public double BrokerTipPrice { get; init; } = 0.25;

    /// <summary>TUNE. A fixed broker's tips over the board's, in haul and in treasure chance, by its standing tier. 0 sells none.
    /// Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> BrokerTipFactors { get; init; } = new[] { 0.0, 0.0, 1.25, 1.25, 1.5, 1.75 };

    /// <summary>TUNE. A travelling broker's <see cref="BrokerTipFactors"/>. Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> TravellerTipFactors { get; init; } = new[] { 0.0, 0.0, 1.5, 1.5, 2.0, 2.5 };

    /// <summary>TUNE. The points of discount a travelling broker that likes the gang adds to a deal. Provisional, the user to confirm.</summary>
    public int TravellerDealDiscount { get; init; } = 10;

    /// <summary>TUNE. What a broker's buyer pays of <see cref="TreasureOffer"/>, by the broker's standing tier: a stranger is paid badly.
    /// 0 finds none. Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> BrokerTreasureFactors { get; init; } = new[] { 0.0, 0.0, 0.6, 1.0, 1.0, 1.0 };

    /// <summary>TUNE. A travelling broker's buyer pays this over <see cref="TreasureOffer"/>. Provisional, the user to confirm.</summary>
    public double TravellerTreasureFactor { get; init; } = 1.15;

    /// <summary>TUNE. How many steps a broker's chain takes, its marked target the last, by the broker's standing tier; 0 starts none.
    /// Provisional, the user to confirm.</summary>
    public IReadOnlyList<int> BrokerChainSteps { get; init; } = new[] { 0, 0, 0, 2, 3, 3 };

    /// <summary>TUNE. How many steps the chain of a nation that honours the gang takes, its marked target the last. It starts one in its
    /// own ports only, at <see cref="BrokerChainChance"/>. Provisional, the user to confirm.</summary>
    public int NationChainSteps { get; init; } = 3;

    /// <summary>TUNE. The chance a broker in port starts a chain in a week. Provisional, the user to confirm.</summary>
    public double BrokerChainChance { get; init; } = 0.5;

    /// <summary>TUNE. What a marked target's haul and treasure chance are over a board tip's, per step of its chain. Provisional, the user to confirm.</summary>
    public double BrokerChainHaul { get; init; } = 2.0;

    /// <summary>TUNE. What a chain's job pays, as a share of its fee band. Provisional, the user to confirm.</summary>
    public double BrokerJobFee { get; init; } = 0.5;

    /// <summary>TUNE. The chance a travelling broker moves on at a week's end. Provisional, the user to confirm.</summary>
    public double BrokerMoveChance { get; init; } = 0.5;

    /// <summary>How many deals a broker offers for the week (<see cref="Broker"/>), both ends included. Provisional, the user to confirm.</summary>
    public (int Min, int Max) BrokerDeals { get; init; } = (2, 4);

    /// <summary>A deal's cut off the market price, a whole percent drawn per deal, both ends included. Provisional, the user to confirm.</summary>
    public (int Min, int Max) BrokerDealDiscount { get; init; } = (20, 40);

    /// <summary>The days a deal stays open from the payday that rolled it, both ends included. Provisional, the user to confirm.</summary>
    public (int Min, int Max) BrokerDealDays { get; init; } = (3, 6);

    /// <summary>The chance a deal is a used plane rather than parts or rockets. Provisional, the user to confirm.</summary>
    public double BrokerDealPlaneChance { get; init; } = 0.15;

    /// <summary>A search request's markup on the market price, paid when it is placed. Provisional, the user to confirm.</summary>
    public double BrokerSearchMarkup { get; init; } = 0.5;

    /// <summary>The days a search request takes to reach the hold. Provisional, the user to confirm.</summary>
    public int BrokerSearchDays { get; init; } = 5;

    /// <summary>How far, in km, the radio operator hears of deals at other ports, per radio room level. Provisional, the user to confirm.</summary>
    public IReadOnlyList<int> RadioDealReachKm { get; init; } = new[] { 300, 1200, 3000 };

    /// <summary>The km the operator's every skill point adds to <see cref="RadioDealReachKm"/>. Provisional, the user to confirm.</summary>
    public int RadioDealReachPerSkillKm { get; init; } = 100;

    /// <summary>The share of <see cref="SellRate"/> a damaged gun or engine fetches (wingmen-market decision 16).</summary>
    public double DamagedSellShare { get; init; } = 0.5;

    /// <summary>The chance each gun or engine of a wreck is ruined and left out of the salvage pool (decision
    /// 18). The wreck burst on the ground, so most of its parts are scrap: parts are some of the salvage, not most (G84).</summary>
    public double SalvageRuinChance { get; init; } = 0.85;

    /// <summary>The chance each munition of a wreck, a rack of rockets or a package of rounds, is ruined. Munitions are
    /// the usual salvage (G84).</summary>
    public double SalvageMunitionsRuinChance { get; init; } = 0.3;

    /// <summary>The chance an enemy the gang downed over land leaves its airframe: one in four, the user's
    /// decision. A plane is a common sight in the pool and its points decide whether the gang can take it.</summary>
    public double SalvageAirframeChance { get; init; } = 0.25;

    /// <summary>The salvage points a won contract gives, per skull of threat. Below four skulls they reach no airframe
    /// without negotiated points. Provisional, the user to confirm.</summary>
    public IReadOnlyList<int> SalvageBasePoints { get; init; } = new[] { 5, 10, 15, 25, 35 };

    /// <summary>The catalogue dollars one salvage point takes (<see cref="SalvageItem.Points"/>).</summary>
    public int SalvagePointValue { get; init; } = 100;

    /// <summary>Opposition budget per skull of threat, in the same dollars as the hangar's prices. A
    /// one-skull patrol buys three planes. Provisional, the user to confirm.</summary>
    public int BudgetPerSkull { get; init; } = 20000;

    /// <summary>The share of the air budget held back for the one reserve wave.</summary>
    public double ReserveShare { get; init; } = 0.33;

    /// <summary>A plane's value multiplier per pilot skill tier, rookie to ace.</summary>
    public IReadOnlyList<double> SkillFactors { get; init; } = new[] { 0.8, 1.0, 1.3, 1.8 };

    /// <summary>The share of a strike's budget spent on flak batteries, and one battery's value.</summary>
    public double FlakShare { get; init; } = 0.3;

    public int FlakBatteryValue { get; init; } = 1500;

    public int MaxFlakBatteries { get; init; } = 4;

    /// <summary>Fewest and most ground targets a strike places.</summary>
    public int MinStrikeTargets { get; init; } = 2;

    public int MaxStrikeTargets { get; init; } = 5;

    /// <summary>Fewest and most ground targets a generated world's base pad takes, by its size: small, medium, large
    /// (PLAN-generated-biomes C15). Provisional, the user to confirm.</summary>
    public IReadOnlyList<(int Min, int Max)> PadTargets { get; init; } = new[] { (2, 3), (3, 4), (4, 5) };

    /// <summary>How far, in metres, a strike's second base pad may lie from its first. Provisional, the user to confirm.</summary>
    public float PadReach { get; init; } = 5000f;

    /// <summary>How far, in metres, a strike's targets may lie from its first target.</summary>
    public float StrikeRadius { get; init; } = 2500f;

    /// <summary>TUNE. The share of strikes that name several sites (<see cref="MissionGenerator.WithSites"/>), and how many
    /// sites one names. Provisional, the user to confirm.</summary>
    public double MultiSiteChance { get; init; } = 0.3;

    public (int Min, int Max) StrikeSites { get; init; } = (2, 3);

    /// <summary>TUNE. The least distance, in metres, between two strike sites' targets, and the most from the first site's
    /// centre to any other site's target. So the sites read as separate bases on one route.</summary>
    public float SiteSpacing { get; init; } = 1500f;

    public float SiteReach { get; init; } = 6000f;

    /// <summary>TUNE. The share of patrols flown along waypoints (<see cref="MissionGenerator.WithWaypoints"/>), how many a route
    /// names, and each leg's length in metres. Provisional, the user to confirm.</summary>
    public double WaypointPatrolChance { get; init; } = 0.5;

    public (int Min, int Max) PatrolWaypoints { get; init; } = (3, 4);

    public (float Min, float Max) PatrolLeg { get; init; } = (2000f, 4000f);

    /// <summary>TUNE. How far along its leg, as a share of the leg, a waypoint patrol's group waits.</summary>
    public float LegPlace { get; init; } = 0.75f;

    /// <summary>TUNE. How near, in metres on the ground plane, a gang plane flies to a waypoint to reach it.</summary>
    public float WaypointRadius { get; init; } = 500f;

    /// <summary>TUNE. The share of strikes that leave a loose crate to hook (<see cref="MissionGenerator.WithCrate"/>, D31).
    /// Provisional, the user to confirm.</summary>
    public double CrateChance { get; init; } = 0.3;

    /// <summary>TUNE. Metres on the ground plane from the first dump's middle to its loose crate, outside the dump's pen.</summary>
    public float CrateOffset { get; init; } = 30f;

    /// <summary>TUNE. The crate hook's sensor (<see cref="CrateHook"/>): a sphere of this radius in metres, its middle this
    /// high over the crate. The ladder pickup's sphere is 100 m round a caboose; a crate's asks a low pass.</summary>
    public float CrateSensorRadius { get; init; } = 25f;

    public float CrateSensorHeight { get; init; } = 15f;

    /// <summary>TUNE. Metres from the crate's sensor within which a level plane's hook swings out.</summary>
    public float CrateHookOutRadius { get; init; } = 300f;

    /// <summary>TUNE. The share of board offers a recon takes (<see cref="ContractBoard.ReconStream"/>) and how many checkpoints
    /// one names. Its checkpoints are spaced and reached as a strike's sites are. Provisional, the user to confirm.</summary>
    public double ReconChance { get; init; } = 0.1;

    public (int Min, int Max) ReconCheckpoints { get; init; } = (2, 4);

    /// <summary>TUNE. A recon checkpoint's zone: its radius on the ground plane and its ceiling over the ground under its middle,
    /// metres. Passing it means flying inside both. Provisional, the user to confirm.</summary>
    public float CheckpointRadius { get; init; } = 400f;

    public float CheckpointCeiling { get; init; } = 150f;

    /// <summary>TUNE. How far, in metres on the ground plane, a recon flies from its last checkpoint to leave.</summary>
    public float ReconLeave { get; init; } = 2000f;

    /// <summary>TUNE. A recon's enemy waits in nets, one off each checkpoint this far from it on the ground plane, metres, drawn
    /// between the two. Each plane circles its spawn point at <see cref="ReconNetOrbit"/>. Provisional, retuned after the user's run.</summary>
    public (float Min, float Max) ReconNetOffset { get; init; } = (1500f, 2000f);

    public float ReconNetOrbit { get; init; } = 400f;

    /// <summary>TUNE. A recon net wakes with a gang plane this near its middle on the ground plane, metres. The low figure
    /// holds under <see cref="CheckpointCeiling"/> over the ground. Provisional, retuned after the user's run.</summary>
    public float ReconNetWake { get; init; } = 1000f;

    public float ReconNetWakeLow { get; init; } = 500f;

    /// <summary>TUNE. A woken recon plane past this many metres of its net's middle breaks off and flies back to sleep in it.
    /// It wakes again on <see cref="ReconNetWake"/>. Provisional, retuned after the user's run.</summary>
    public float ReconNetLeash { get; init; } = 3000f;

    /// <summary>TUNE. B12: the share of a broker's board offers a smuggling run takes (<see cref="ContractBoard.SmuggleStream"/>), and how
    /// many checkpoints one names, the last the drop. Provisional, the user to confirm.</summary>
    public double SmuggleChance { get; init; } = 0.1;

    public (int Min, int Max) SmuggleCheckpoints { get; init; } = (3, 4);

    /// <summary>TUNE. A smuggling run's ceiling over the built ground under the plane, metres, and the seconds a plane may stay
    /// over it unseen. Provisional, the user to confirm.</summary>
    public float SmuggleCeiling { get; init; } = 120f;

    public float SmuggleGrace { get; init; } = 3f;

    /// <summary>TUNE. Seconds after a plane's launch in which a smuggling run's ceiling is not watched, the time to get down under it.</summary>
    public float SmuggleLaunchGrace { get; init; } = 15f;

    /// <summary>TUNE. A smuggling run's clock: its route's length at <see cref="SmuggleCruise"/> m/s plus <see cref="SmuggleSlack"/>
    /// seconds (<see cref="MissionGenerator.SmuggleClock"/>). Provisional, the user to confirm.</summary>
    public float SmuggleCruise { get; init; } = 60f;

    public float SmuggleSlack { get; init; } = 60f;

    /// <summary>TUNE. The share of a smuggling run's fee each alert cuts, and the least share it pays (<see cref="SmugglePay"/>).
    /// Provisional, the user to confirm.</summary>
    public double SmuggleAlertCut { get; init; } = 0.2;

    public double SmugglePayFloor { get; init; } = 0.4;

    /// <summary>TUNE. A smuggling run's fee over the board's band, above every other job's. Provisional, the user to confirm.</summary>
    public double SmugglingFeeFactor { get; init; } = 1.45;

    /// <summary>TUNE. The heat a won smuggling run draws on top of its broker work (<see cref="Heat.GainOf"/>). Provisional, the user to confirm.</summary>
    public int HeatSmuggleWon { get; init; } = 5;

    /// <summary>The share of the board's offers a rescue takes (<see cref="ContractBoard.RescueStream"/>). Provisional, the user to confirm.</summary>
    public double RescueChance { get; init; } = 0.04;

    /// <summary>A rescue's fee over the board's band. Provisional, the user to confirm.</summary>
    public double RescueFeeFactor { get; init; } = 1.3;

    /// <summary>TUNE. The share of a railed biome port's offers a train defence takes (<see cref="ContractBoard.TrainDefenceStream"/>). It is
    /// under each drawn job's even share, so it stays rarer. Provisional, the user to confirm.</summary>
    public double TrainDefenceChance { get; init; } = 0.05;

    /// <summary>TUNE. The longest a train job's run lasts at <see cref="Train.Speed"/>: a longer route starts the train this far before
    /// its end. A route shorter than <see cref="TrainRunLeastMinutes"/> stays as it is. Provisional, the user to confirm.</summary>
    public float TrainRunMostMinutes { get; init; } = 8f;

    /// <summary>TUNE. The shortest run a train job aims for. A route cannot be lengthened, so one under it, down to
    /// <see cref="Train.ShortestRoute"/>, runs as it is. Provisional, the user to confirm.</summary>
    public float TrainRunLeastMinutes { get; init; } = 4f;

    /// <summary>TUNE. The share of a railed biome port's offers a train attack takes (<see cref="ContractBoard.TrainAttackStream"/>), of
    /// those the train defence leaves. Provisional, the user to confirm.</summary>
    public double TrainAttackChance { get; init; } = 0.05;

    /// <summary>TUNE. The share of a biome port's strikes, ground defences, recons and patrols that are about a set piece
    /// (<see cref="ContractBoard.SetPieceStream"/>). Provisional, the user to confirm.</summary>
    public double SetPieceChance { get; init; } = 0.3;

    /// <summary>Days a downed wingman's rescue stays on the moored board after the sortie's days. Provisional, the user to confirm.</summary>
    public int RescueExpiryDays { get; init; } = 4;

    /// <summary>The most days a downed wingman waits from the day he went down, his rescue offered or taken. Past it he
    /// leaves the crew and his rescue is withdrawn (<see cref="Jobs.LoseUnrescued"/>). Provisional, the user to confirm.</summary>
    public int RescueMaxDays { get; init; } = 7;

    /// <summary>The chance a wingman who bailed out behind the lines is offered a rescue at all (<see cref="Jobs.RescueOfferStream"/>);
    /// without one he leaves the crew. Provisional, the user to confirm.</summary>
    public double RescueOfferChance { get; init; } = 0.2;

    /// <summary>The pickup plane's stock airframe id, as a gang plane's build names it. Provisional, the user to confirm.</summary>
    public int RescuePickupAirframe { get; init; } = 5;

    /// <summary>Seconds after the site is reached before the pickup comes in. Provisional, the user to confirm.</summary>
    public float RescuePickupDelay { get; init; } = 5f;

    /// <summary>Seconds the pickup waits stopped on the ground. Provisional, the user to confirm.</summary>
    public float RescueWaitSeconds { get; init; } = 20f;

    /// <summary>Metres from touchdown, on the ground plane, where the pickup's approach starts. Provisional, the user to confirm.</summary>
    public float RescueApproach { get; init; } = 600f;

    /// <summary>The least height of the approach's start over touchdown, metres. Provisional, the user to confirm.</summary>
    public float RescueApproachHeight { get; init; } = 120f;

    /// <summary>The most height of the approach's start over touchdown, metres: a site needing more to clear its ground holds no run on that heading. Provisional, the user to confirm.</summary>
    public float RescueApproachCeiling { get; init; } = 400f;

    /// <summary>The approach leg's least clearance over its ground, metres, tapering to none at the flare. Provisional, the user to confirm.</summary>
    public float RescueClearance { get; init; } = 30f;

    /// <summary>The pickup's speed down its approach and flare, m/s; it rolls out at the follower's taxi speed. Provisional, the user to confirm.</summary>
    public float RescueApproachSpeed { get; init; } = 35f;

    /// <summary>Metres before touchdown where the pickup flares. Provisional, the user to confirm.</summary>
    public float RescueFlare { get; init; } = 150f;

    /// <summary>The flare's height over touchdown, metres. Provisional, the user to confirm.</summary>
    public float RescueFlareHeight { get; init; } = 8f;

    /// <summary>Metres from touchdown to the stop, centred on the site. Provisional, the user to confirm.</summary>
    public float RescueRollout { get; init; } = 60f;

    /// <summary>The most rise the rollout's ground may have, metres. Provisional, the user to confirm.</summary>
    public float RescueRunRise { get; init; } = 2f;

    /// <summary>The radius around each flare and rollout sample no original node may stand in, metres. Provisional, the user to confirm.</summary>
    public float RescueRunClear { get; init; } = 10f;

    /// <summary>The take-off run's ground may rise this many metres per metre past the stop. Provisional, the user to confirm.</summary>
    public float RescueClimbOut { get; init; } = 0.1f;

    /// <summary>How far, in metres on the ground plane, the pickup flies from the site once airborne to have left the area. Provisional, the user to confirm.</summary>
    public float RescueLeave { get; init; } = 1200f;

    /// <summary>The share of offers an air race takes where the world has a course (<see cref="ContractBoard.AirRaceStream"/>).
    /// Provisional, the user to confirm.</summary>
    public double AirRaceChance { get; init; } = 0.1;

    /// <summary>The AI rivals an air race seats after the wing. Provisional, the user to confirm.</summary>
    public int AirRaceRivals { get; init; } = 3;

    /// <summary>An air race's window in minutes. Provisional, the user to confirm.</summary>
    public int AirRaceMinutes { get; init; } = 5;

    /// <summary>The most cash one air race takes as its stake. Provisional, the user to confirm.</summary>
    public int AirRaceMaxStake { get; init; } = 5000;

    /// <summary>The step the flight check moves an air race's stake by. Provisional, the user to confirm.</summary>
    public int AirRaceStakeStep { get; init; } = 500;

    /// <summary>What an air race pays by finishing place, first first, as multiples of the stake; any other place pays
    /// nothing (<see cref="AirRacePurse"/>). Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> AirRacePurses { get; init; } = new[] { 4.0, 2.0, 1.0 };

    /// <summary>How far, in metres, the flight starts from the area's centre.</summary>
    public float StartDistance { get; init; } = 3000f;

    /// <summary>The lowest altitude, in metres, the flight or an enemy starts at.</summary>
    public float MinStartAltitude { get; init; } = 300f;

    /// <summary>The radius, in metres, of the ring a strike's defenders start on. A defender with no target turns back past it
    /// and circles at it (<c>Opposition.StepRings</c>).</summary>
    public float DefenderRing { get; init; } = 800f;

    /// <summary>The fewest metres, on the ground plane, between an enemy live at the start and the gang's launch point.
    /// That is the flight's start, or the mooring a near sortie drops from. A duel's and a mutiny's head-on layouts are exempt.
    /// Provisional, the user to tune.</summary>
    public float SpawnClearance { get; init; } = 2000f;

    /// <summary>The half-angle, in degrees, of the cone about the launch's tail no enemy live at the start stands in
    /// nearer than <see cref="TailConeDistance"/>. Provisional, the user to tune.</summary>
    public float TailConeDeg { get; init; } = 60f;

    public float TailConeDistance { get; init; } = 5000f;

    /// <summary>The arc, in degrees off the flight's approach bearing, a raid's first wave comes in on.
    /// Zero is the flight's own side; 180 is the reserve's far side. The side is drawn. Provisional, the user to tune.</summary>
    public (float Min, float Max) RaidArcDeg { get; init; } = (90f, 150f);

    /// <summary>The seconds a raid's first wave reaches the defended centre after the gang could, both at
    /// <see cref="CruiseSpeed"/> from their starts, so the gang can intercept. Provisional, the user to tune.</summary>
    public float RaidHeadStartSeconds { get; init; } = 30f;

    /// <summary>The ground speed, in metres a second, the head start is reckoned at. Provisional, the user to tune.</summary>
    public float CruiseSpeed { get; init; } = 90f;

    /// <summary>The metres from the flight's start bounty hunters come in at, fanned on an arc of
    /// <see cref="HunterArcDeg"/> either side of the flight's tail. Provisional, the user to tune.</summary>
    public float HunterDistance { get; init; } = 3000f;

    public float HunterArcDeg { get; init; } = 60f;

    /// <summary>Seconds after the start a patrol's reserve wave arrives.</summary>
    public int ReserveDelaySeconds { get; init; } = 120;

    /// <summary>The steepest ground, in degrees, a target's footprint may stand on.</summary>
    public float MaxPlacementSlopeDeg { get; init; } = 8f;

    /// <summary>How far, in metres, the placer may move a target from its requested point. Hawaii's
    /// land candidates sit on hillsides, and flat ground lies within this of every strike's.</summary>
    public float MaxPlacementShift { get; init; } = 1000f;

    /// <summary>The spacing, in metres, of the placer's search rings.</summary>
    public float PlacementSearchStep { get; init; } = 50f;

    /// <summary>Each prefab's footprint radius in metres, the half-diagonal of the model it copies
    /// (<c>unit31</c> 23 by 30 m, <c>aagun01</c> 18 by 18 m). A prefab not listed takes the default.</summary>
    public IReadOnlyDictionary<string, float> PrefabFootprints { get; init; } = new Dictionary<string, float>(StringComparer.Ordinal)
    {
        ["supply_dump"] = 19f,
        ["flak_battery"] = 13f,
    };

    public float DefaultFootprint { get; init; } = 30f;

    /// <summary>The share of the fee each secondary objective met adds.</summary>
    public double SecondaryBonusShare { get; init; } = 0.25;

    /// <summary>The share of its thrust a damaged engine still delivers (career-loop decision 14). Thrust is
    /// the scalar the hangar's engine pick sets, so top speed falls by less than the share lost.</summary>
    public float DamagedEngineThrust { get; init; } = 0.85f;

    /// <summary>Metres from the centreline a gun muzzle still sits in the nose zone; one further
    /// out sits in its wing's zone. A hit on either zone may break that zone's muzzle. The innermost stock wing
    /// pair sits at 0.998 m (Devastator, Upper Inner Wing Guns). The outermost fuselage pair sits at 0.85 m (Kestrel, group 3).</summary>
    public float FuselageHalfWidth { get; init; } = 0.9f;

    /// <summary>Days a sortie takes, travel to the area and back included.</summary>
    public int SortieDays { get; init; } = 2;

    /// <summary>Metres on the ground plane within which every objective of a near sortie lies from
    /// the mooring (zeppelin-travel decision 13). Provisional, the user to confirm.</summary>
    public float MooringRadius { get; init; } = 6000f;

    /// <summary>The lowest altitude, in metres, the gang's zeppelin holds at its mooring, so the
    /// trapeze and the cargo bay launch clear of the ground. Provisional, the user to confirm.</summary>
    public float MooringMinAltitude { get; init; } = 400f;

    /// <summary>TUNE: the crawl, in m/s, of a surrendered prize and of the gang's zeppelin on its racetrack. A
    /// plane docks or boards at 22 m/s or more, so it still catches the hull up. Provisional, the user to confirm.</summary>
    public float HullDriftSpeed { get; init; } = 5f;

    /// <summary>TUNE: the fastest a career's hull turns, in degrees a second. Every shipped record but IA1's says 5. IA1's 15
    /// swings a bow into a plane alongside faster than it can fly clear. Provisional, the user to confirm.</summary>
    public float HullTurnRate { get; init; } = 5f;

    /// <summary>TUNE: the straights, in metres, of the racetrack the gang's zeppelin flies on a generated world.</summary>
    public float MooringTrackStraight { get; init; } = 1500f;

    /// <summary>TUNE: the radius, in metres, of that racetrack's half circles.</summary>
    public float MooringTrackRadius { get; init; } = 400f;

    /// <summary>The least air, in metres, a flown hull's keel keeps over the tallest ground, water or building under its
    /// route, on every world (<see cref="KeelClearance.Rise"/>). A route is raised to it, never lowered. It leaves room
    /// under a transport's crane for the boarding approach. Provisional, the user to confirm.</summary>
    public float HullClearance { get; init; } = 100f;

    /// <summary>Seconds the captain hangs on the gang zeppelin's trapeze before the drop (zeppelin-travel
    /// decision 14). Provisional, the user to confirm.</summary>
    public float TrapezeHangSeconds { get; init; } = 2f;

    /// <summary>Seconds a near sortie's fly-out after MISSION COMPLETED lasts: the time to fly home
    /// and hook up before it ends on the ferry fee. Provisional, the user to confirm.</summary>
    public float HomewardSeconds { get; init; } = 120f;

    /// <summary>The ferry fee per plane flown and per skull of threat (zeppelin-travel decision 30), on a near sortie
    /// that ends other than on the hook. Threat 1 pays $50 a plane, threat 5 $250.</summary>
    public int FerryFeePerThreat { get; init; } = 50;

    /// <summary>Seconds a downed captain is offered the relaunch before the sortie ends (zeppelin-travel
    /// decision 15). Provisional, the user to confirm.</summary>
    public float RelaunchWaitSeconds { get; init; } = 10f;

    /// <summary>The share of the cash raiders plunder when a base defence is lost (zeppelin-travel decision 17).
    /// Provisional, the user to confirm.</summary>
    public double DefencePlunderShare { get; init; } = 0.25;

    /// <summary>The ordnance on every pylon of a base defence's raider: the torpedo, a round the gas
    /// bags take (<c>DAMAGES_ZEPPELIN</c>). Provisional, the user to confirm.</summary>
    public string DefenceRaiderOrdnance { get; init; } = "wep_14";

    /// <summary>The nearest a raider launches a torpedo from, metres. A torpedo flies 1200 (its <c>RANGE</c>).
    /// It cannot be shot for its first 300, so the gang gets part of its flight to shoot it down. Provisional.</summary>
    public float RaiderTorpedoMinRangeM { get; init; } = 600f;

    /// <summary>Metres from the mooring toward the first wave the hunt's navy hull holds at (B15). That is clear of
    /// the gang's hull. Provisional, the user to confirm.</summary>
    public float HuntStandoff { get; init; } = 1000f;

    /// <summary>The share of the gang's turrets' scatter each point of the best gunner's skill takes off on a base defence
    /// (decision 20). Skill 9 fires at a tenth. Provisional, the user to confirm.</summary>
    public double GunnerScatterCutPerSkill { get; init; } = 0.1;

    /// <summary>A bounty's fee over the board's band at its threat (phase 4 B15). Provisional, the user to confirm.</summary>
    public double BountyFeeFactor { get; init; } = 1.1;

    /// <summary>A duel's fee over the board's band at its threat: honour pays. Provisional, the user to confirm.</summary>
    public double DuelFeeFactor { get; init; } = 1.2;

    /// <summary>A client defence's fee over the board's band at its threat: defending a hull is hard
    /// (phase 4 B16). Provisional, the user to confirm.</summary>
    public double ClientDefenceFeeFactor { get; init; } = 1.3;

    /// <summary>The seconds an escort's client hull must stay flying to meet its primary (phase 4 B14).
    /// Provisional, the user to confirm.</summary>
    public float EscortSeconds { get; init; } = 240f;

    /// <summary>How far, in metres, a ground defence's buildings may lie from its first (phase 4 B19). It is
    /// tighter than <see cref="StrikeRadius"/>, so the raid has one place to strike. TUNE.</summary>
    public float GroundDefenceRadius { get; init; } = 1400f;

    /// <summary>A ground defence's <see cref="RaidHeadStartSeconds"/>. The gang meets the raiders before the buildings. TUNE.</summary>
    public float GroundDefenceHeadStartSeconds { get; init; } = 60f;

    /// <summary>The least share of its pad's or square's room a ground defence's building stands out from the middle.
    /// A strike's is 0.6, and the rim keeps the buildings far apart. TUNE.</summary>
    public float GroundDefenceRim { get; init; } = 0.9f;

    /// <summary>The factor on a ground defence building's health, so it outlasts a raider's first pass. TUNE.</summary>
    public float GroundDefenceHealthScale { get; init; } = 3f;

    /// <summary>The share of a ground defence's buildings, flak not counted, whose loss loses the contract
    /// once strictly passed (phase 4 B19). That is 2 of 2, 2 of 3, 3 of 4, 3 of 5. Provisional, the user to confirm.</summary>
    public double GroundDefenceLossShare { get; init; } = 0.5;

    /// <summary>A ground defence raider's <c>rating_biases</c> weight toward the site's buildings (phase 4 B19), 562 m
    /// of rank. The player's weight is worth 360 m, so a building wins at an equal distance. Provisional, the user to confirm.</summary>
    public float GroundDefenceSiteBias { get; init; } = 0.75f;

    /// <summary>A zeppelin assault's fee over the board's band at its threat: its gas bags take only
    /// torpedoes, which the gang buys (phase 4 B12). Provisional, the user to confirm.</summary>
    public double ZeppelinAssaultFeeFactor { get; init; } = 1.4;

    /// <summary>What an assault's enemy zeppelin costs the opposition budget, one skull's worth; its
    /// escort is bought from the rest (phase 4 B12). Provisional, the user to confirm.</summary>
    public int ZeppelinHullValue { get; init; } = 10_000;

    /// <summary>TUNE (#433): the fewest planes escorting an assault's or a raid's hull, this many more than the
    /// contract's skulls. The hull's cost leaves a one-skull job one plane where a patrol flies two in its first
    /// wave. Provisional, the user to confirm.</summary>
    public int MinHullEscortOverThreat { get; init; } = 1;

    /// <summary>TUNE (#433): the share of a prize's engines dead before its escort down strikes its colours. The hull
    /// itself must be hurt; every engine dead strikes it alone. Provisional, the user to confirm.</summary>
    public double SurrenderEngineShare { get; init; } = 0.5;

    /// <summary>The prisoners a captured zeppelin yields, its captain first (A5's ranks), and the
    /// crates it carries, all of one goods kind (B13). Provisional, the user to confirm.</summary>
    public int PrizeZeppelinCaptives { get; init; } = 3;

    public int PrizeZeppelinCrates { get; init; } = 2;

    /// <summary>A boarded cargo raid's crates past the assault's <see cref="PrizeZeppelinCrates"/>, per
    /// contract skull (phase 4 B11). Provisional, the user to confirm.</summary>
    public int CargoRaidCratesPerThreat { get; init; } = 1;

    /// <summary>Metres between the captain and the ace at a duel's start, head-on at one altitude.
    /// Provisional, the user to confirm.</summary>
    public float DuelDistance { get; init; } = 2000f;

    // A9: the enemy airframes of a target with no planes of its own.

    /// <summary>Per contract skull, one to five, the highest campaign unlock threshold
    /// (<c>HangarEconomy.Airframes[id].Availability</c>) an enemy flies when its target has no aircraft
    /// list. Read by <see cref="MissionGenerator.EnemyAirframes"/>. Provisional, the user to confirm.</summary>
    public IReadOnlyList<int> UnlockedByThreat { get; init; } = new[] { 3, 7, 11, 15, 19 };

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

    /// <summary>The jobs that attack civilian targets: a cargo raid robs merchants, as <see cref="CodeBreakingJobs"/> holds.</summary>
    public IReadOnlyList<JobType> CivilianJobs { get; init; } = new[] { JobType.CargoRaid };

    /// <summary>The heat every payday takes off, whatever the week gained.</summary>
    public int HeatDecayPerWeek { get; init; } = 5;

    /// <summary>The heat the law's hunt beaten takes off (every raider down), so the next payday raises none. Provisional, the user to tune.</summary>
    public int HeatHuntBeaten { get; init; } = 20;

    /// <summary>The share of a contract's heat one No questions point cuts, never below none.</summary>
    public double NoQuestionsHeatCut { get; init; } = 0.5;

    /// <summary>A lawful port's weekly fee per heat point from <see cref="Heat.FeeLine"/>: $500 at 25.</summary>
    public int LawFeePerHeat { get; init; } = 20;

    /// <summary>The hunters' ambush chance on a trip into the hunted region, rolled apart from the trip's own.</summary>
    public double HuntedAmbushChance { get; init; } = 0.25;

    /// <summary>The fame a met primary, an ace downed and each prize taken bring (<see cref="Heat.FameOf"/>).</summary>
    public int FamePerContract { get; init; } = 1;

    public int FamePerAce { get; init; } = 3;

    public int FamePerPrize { get; init; } = 2;

    /// <summary>The fame the gang needs before a port's board offers its world's Instant Action presets as unique contracts
    /// (<see cref="UniqueContracts"/>). Provisional, the user to confirm.</summary>
    public int UniqueFameThreshold { get; init; } = 10;

    /// <summary>A unique contract's fee over the middle of its threat's band, after the job's own factor. Provisional, the user to confirm.</summary>
    public double UniqueFeeFactor { get; init; } = 1.5;

    /// <summary>The chance a board refresh with no unique offer standing and no preset left draws a scenario into the slot
    /// (<see cref="UniqueContracts.ScenarioAt"/>). Provisional, the user to confirm.</summary>
    public double ScenarioOfferChance { get; init; } = 0.25;

    /// <summary>The fame an exhibition brings with every danger zone flown, a share of it for a share flown. Provisional, the user to confirm.</summary>
    public int ExhibitionFame { get; init; } = 3;

    /// <summary>The chance per fame point that a board offer takes the higher of its two threat draws
    /// (<see cref="Heat.ReachesHigh"/>). The chance stops at its most, half the offers from 50 fame.</summary>
    public double FameBoardReachPerPoint { get; init; } = 0.01;

    public double FameBoardReachMax { get; init; } = 0.5;

    /// <summary>The fame per skill point a recruit's band is lifted (<see cref="Heat.RecruitLift"/>).</summary>
    public int FamePerRecruitPoint { get; init; } = 20;

    // A6: how often an event fires (CareerEvents). Every value is provisional, the user to confirm.

    /// <summary>The chance an event fires at each trigger: on arrival, at a payday spent moored and on a trip. A trigger
    /// missing from the map never fires, so an empty map switches events off (<see cref="Quiet"/>).</summary>
    public IReadOnlyDictionary<EventTrigger, double> EventChances { get; init; } = new Dictionary<EventTrigger, double>
    {
        [EventTrigger.Arrival] = 0.3,
        [EventTrigger.Payday] = 0.25,
        [EventTrigger.Trip] = 0.3,
    };

    /// <summary>The days after an event fires in which no other fires.</summary>
    public int EventCooldownDays { get; init; } = 5;

    // A8: the moneylender's collectors (living-sky decision 11). Provisional, the user to confirm.

    /// <summary>The penalty on top of the missed instalment when the debt warning is paid at once (<see cref="Jobs.ArrearsDue"/>).</summary>
    public int ArrearsPenalty { get; init; } = 500;

    /// <summary>Whether a missed instalment warns and then sends the collectors; <see cref="Quiet"/> switches it off with the events.</summary>
    public bool Collectors { get; init; } = true;

    // PLAN-career-legends-coop A1: the career options' numbers (decisions 15, 17). Provisional, the user to confirm.

    /// <summary>A Privateer start's cash and its standing with the starting region's nation, whose letter of marque it
    /// holds. It owes nothing.</summary>
    public (int Cash, int Standing) PrivateerStart { get; init; } = (3000, 40);

    /// <summary>How many times <see cref="HeatDecayPerWeek"/> a Privateer's heat cools by.</summary>
    public int PrivateerHeatDecayFactor { get; init; } = 2;

    /// <summary>A Notorious start's cash, heat and standing with every map nation (every port's owner). It owes nothing.</summary>
    public (int Cash, int Heat, int Standing) NotoriousStart { get; init; } = (40000, 60, -30);

    /// <summary>The Generous economy's scales on contract fees and on what the gang pays; starting cash and debt keep theirs.</summary>
    public (double Fees, double Costs) GenerousScales { get; init; } = (1.25, 0.8);

    /// <summary>The Harsh economy's scales, as <see cref="GenerousScales"/>.</summary>
    public (double Fees, double Costs) HarshScales { get; init; } = (0.8, 1.25);

    /// <summary>The scale on every contract fee the board rolls, set by the economy (<see cref="For"/>). It sits inside the
    /// board's rounding, so the offer shows what the debrief pays.</summary>
    public double FeeScale { get; init; } = 1.0;

    /// <summary>The scale on <see cref="Market.BuyPrice"/> and the queue's repair bill, inside their rounding, set by the
    /// economy (<see cref="For"/>). Those price the decoded catalogue, which no tune holds.</summary>
    public double CostScale { get; init; } = 1.0;

    /// <summary>Whether a captain's Killed roll stands, set by <see cref="For"/> under Ironman with pilot death on (phase 6
    /// decision 19); otherwise it lands badly hurt.</summary>
    public bool CaptainMortal { get; init; }

    // PLAN-career-legends-coop A3: the Legends calendar (decision 2). Provisional, the user to confirm.

    /// <summary>Whether Legends acts open: off, no act starts and the skip never stops for one, though the calendar is saved.</summary>
    public bool LegendsOn { get; init; } = true;

    /// <summary>The week the first Legends act opens on, counted from 1 as the timeline heads it: its first day.</summary>
    public int LegendsFirstWeek { get; init; } = 4;

    /// <summary>The weeks between one Legends act's day and the next's, in <see cref="Legends.Shipped"/>'s order.</summary>
    public int LegendsWeeksApart { get; init; } = 6;

    /// <summary>The days before a Legends act's day its warning is due (<see cref="Legends.Warned"/>).</summary>
    public int LegendsWarningDays { get; init; } = 14;

    /// <summary>These tunes as a career started with <paramref name="options"/> runs on, called on base tunes once. The
    /// position sets the starting cash and debt and a Privateer's heat decay. The economy sets <see cref="FeeScale"/> and
    /// <see cref="CostScale"/>, and scales the costs the tunes hold, each rounded here. Pilot death off folds every
    /// Killed odds into BadlyHurt, so the same roll lands badly hurt. Ironman sets <see cref="CaptainMortal"/>. Default
    /// options change no value.</summary>
    public CareerTunes For(CareerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var (fees, costs) = options.Economy switch
        {
            CareerEconomy.Generous => GenerousScales,
            CareerEconomy.Harsh => HarshScales,
            _ => (1.0, 1.0),
        };
        int Cost(int dollars) => (int)Math.Round(dollars * costs, MidpointRounding.AwayFromZero);
        (double, double, double) Odds((double Wounded, double BadlyHurt, double Killed) o) =>
            options.PilotDeath ? o : (o.Wounded, o.BadlyHurt + o.Killed, 0.0);
        var (cash, debt) = options.Position switch
        {
            StartingPosition.Privateer => (PrivateerStart.Cash, 0),
            StartingPosition.Notorious => (NotoriousStart.Cash, 0),
            _ => (StartingCash, StartingDebt),
        };
        return this with
        {
            StartingCash = cash,
            StartingDebt = debt,
            HeatDecayPerWeek = options.Position == StartingPosition.Privateer ? HeatDecayPerWeek * PrivateerHeatDecayFactor : HeatDecayPerWeek,
            FeeScale = fees,
            CostScale = costs,
            UpkeepPerModuleLevel = Cost(UpkeepPerModuleLevel),
            UpgradeCosts = UpgradeCosts.Select(Cost).ToArray(),
            ZeppelinClassPrices = ZeppelinClassPrices.ToDictionary(p => p.Key, p => Cost(p.Value)),
            ZeppelinWiresPrice = Cost(ZeppelinWiresPrice),
            GasCellsRepairCost = Cost(GasCellsRepairCost),
            FuelPerDay = Cost(FuelPerDay),
            FerryFeePerThreat = Cost(FerryFeePerThreat),
            LawFeePerHeat = Cost(LawFeePerHeat),
            BailedInjuryOdds = Odds(BailedInjuryOdds),
            BailedHeavyInjuryOdds = Odds(BailedHeavyInjuryOdds),
            RodeDownInjuryOdds = Odds(RodeDownInjuryOdds),
            RodeDownHeavyInjuryOdds = Odds(RodeDownHeavyInjuryOdds),
            CaptainMortal = options.Ironman && options.PilotDeath,
        };
    }

    /// <summary>These tunes with every offer a commission at its region's danger and no tip, for a board whose rolled job and threat must stand.</summary>
    public CareerTunes Paid() => this with { CommissionShares = new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 1.0 }, CommissionThreats = null };

    /// <summary>What <paramref name="plane"/> costs the gang each payday, flown or not.</summary>
    public int UpkeepOf(PlaneInstance plane) =>
        (int)Math.Round((plane ?? throw new ArgumentNullException(nameof(plane))).WholeValue * PlaneUpkeepShare * CostScale, MidpointRounding.AwayFromZero);

    /// <summary>A per-level row's value at module <paramref name="level"/>, clamped to the row.</summary>
    public static T AtLevel<T>(IReadOnlyList<T> row, int level) => row[Math.Clamp(level, 1, row.Count) - 1];

    /// <summary>The fee band for <paramref name="threat"/>, clamped to one to five skulls.</summary>
    public (int Min, int Max) FeeBand(int threat) => FeeBands[Math.Clamp(threat, 1, FeeBands.Count) - 1];

    /// <summary>What a <paramref name="job"/> contract's fee is over the board's band. It is 1 but for a bounty, a duel, an assault, the three
    /// defences, a train defence and a smuggling run.</summary>
    public double FeeFactor(JobType job) => job switch
    {
        JobType.Bounty => BountyFeeFactor,
        JobType.Duel => DuelFeeFactor,
        JobType.ClientDefence or JobType.Escort or JobType.GroundDefence or JobType.TrainDefence => ClientDefenceFeeFactor,
        JobType.ZeppelinAssault => ZeppelinAssaultFeeFactor,
        JobType.Smuggling => SmugglingFeeFactor,
        JobType.AirRace => 0.0,
        JobType.Rescue => RescueFeeFactor,
        _ => 1.0,
    };

    /// <summary>What an air race staked <paramref name="stake"/> pays at finishing <paramref name="place"/> (1 for first), by
    /// <see cref="AirRacePurses"/>; 0 for no finish (place 0) or a place past the table.</summary>
    public int AirRacePurse(int stake, int place) =>
        place >= 1 && place <= AirRacePurses.Count ? (int)Math.Round(Math.Max(0, stake) * AirRacePurses[place - 1], MidpointRounding.AwayFromZero) : 0;

    /// <summary>The share of its fee a smuggling run pays after <paramref name="alerts"/> alerts: <see cref="SmuggleAlertCut"/> less
    /// per alert, never under <see cref="SmugglePayFloor"/>.</summary>
    public double SmugglePay(int alerts) => Math.Max(SmugglePayFloor, 1.0 - (Math.Max(0, alerts) * SmuggleAlertCut));

    /// <summary>The share of its fee and <see cref="ExhibitionFame"/> an exhibition pays for <paramref name="result"/>'s zones flown
    /// over its zones. A show with no zones pays all of it for a met primary, none without.</summary>
    public static double ExhibitionPay(SortieResult result) =>
        (result ?? throw new ArgumentNullException(nameof(result))).Zones <= 0 ? (result.PrimaryMet ? 1.0 : 0.0) : Math.Clamp((double)result.ZonesFlown / result.Zones, 0.0, 1.0);

    /// <summary><paramref name="region"/>'s threat floor, one to five skulls; 1 for a region the tunes omit.</summary>
    public int ThreatFloorOf(CareerRegion region) => Math.Clamp(ThreatFloors.TryGetValue(region, out int floor) ? floor : 1, 1, 5);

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

    /// <summary>The work hours a day of a mechanic of <paramref name="skill"/>, rounded to the hour.</summary>
    public int MechanicHoursFor(int skill) => (int)Math.Round(
        MechanicHours.AtZero + ((MechanicHours.AtNine - MechanicHours.AtZero) * Math.Clamp(skill, 0, CrewMember.MaxSkill) / (double)CrewMember.MaxSkill),
        MidpointRounding.AwayFromZero);

    /// <summary>The salvage points a contract of <paramref name="threat"/> skulls gives with <paramref name="negotiated"/>
    /// Salvage points spent on it.</summary>
    public int SalvagePoints(int threat, int negotiated = 0) =>
        AtLevel(SalvageBasePoints, threat) + (Math.Max(0, negotiated) * AtLevel(NegotiatedSalvagePoints, threat));

    /// <summary>The seconds a wingman of <paramref name="talker"/> (clamped to 0 to 9) takes to obey.</summary>
    public float OrderDelay(int talker) => ByTalker(OrderDelaySeconds, talker);

    /// <summary>The Cover break-off distance of a wingman of <paramref name="talker"/>.</summary>
    public float CoverLeash(int talker) => ByTalker(CoverLeashMetres, talker);

    /// <summary>Whether a <paramref name="kind"/> bonus suits a <paramref name="job"/> contract (<see cref="BonusJobs"/>).
    /// A duel's hit rate takes the weapon kill's place (full-board decision 15); a base defence, paying no fee, carries none.
    /// An escort's timed primary and a train's run leave no finish time to beat.</summary>
    public bool BonusSuits(BonusKind kind, JobType job) =>
        job != JobType.Defence
        && !(kind == BonusKind.WeaponKill && job == JobType.Duel)
        && !(kind == BonusKind.UnderTime && job is JobType.Escort or JobType.TrainDefence)
        && (!BonusJobs.TryGetValue(kind, out var jobs) || jobs.Contains(job));

    /// <summary>The price of one rocket of <paramref name="weaponId"/>.</summary>
    public int RocketPrice(string weaponId) =>
        RocketPrices.TryGetValue(weaponId, out int price) ? price : DefaultRocketPrice;

    /// <summary>The rockets in one rack of <paramref name="weaponId"/> (<see cref="RocketRacks"/>).</summary>
    public int RocketRack(string weaponId) =>
        RocketRacks.TryGetValue(weaponId, out int rack) ? rack : 1;

    private static float ByTalker((float AtZero, float AtNine) ends, int talker) =>
        ends.AtZero + ((ends.AtNine - ends.AtZero) * Math.Clamp(talker, 0, CrewMember.MaxSkill) / CrewMember.MaxSkill);
}
