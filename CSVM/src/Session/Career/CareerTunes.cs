using System;
using System.Collections.Generic;
using System.Linq;

namespace CSVM.Session.Career;

/// <summary>
/// Every economy number the career uses, in one place. The career is remake-only, so each value
/// is a tune for playtesting, not a decode; the design's starting figures are in
/// <c>docs/career-mode.md</c>, "Economy tunes". Prices of planes, guns, engines and armour are not
/// here: they are the decoded hangar economy's (<see cref="Flight.Hangar.HangarEconomy"/>). A record, so
/// <see cref="For"/> derives a career's tunes from its options with <c>with</c>. The numbers one part of the career
/// reads stand in that part's record, a property here. What several parts read stands on this type.
/// </summary>
public sealed record CareerTunes
{
    /// <summary>Days between paydays.</summary>
    public const int DaysPerWeek = 7;

    /// <summary>A reveal that leaves nothing hidden, the radio room's top level.</summary>
    public const int RevealAll = int.MaxValue;

    /// <summary>The defaults the design starts from.</summary>
    public static CareerTunes Default { get; } = new();

    /// <summary>The defaults with every event switched off, for a test's career that must not be blocked by an
    /// event it did not ask for. Tunes are not saved, so a loaded career runs on <see cref="Default"/> for its options.</summary>
    public static CareerTunes Quiet { get; } = new() { Travel = new() { EventChances = new Dictionary<EventTrigger, double>() }, Collectors = false };

    /// <summary>Heat and fame, the rivals, the factions' standing and the legends.</summary>
    public HeatTunes Heat { get; init; } = new();

    /// <summary>The hands, their wages, morale, skills and traits, and the recruits.</summary>
    public CrewTunes Crew { get; init; } = new();

    /// <summary>The gang's zeppelin, its trips and the events on the way.</summary>
    public TravelTunes Travel { get; init; } = new();

    /// <summary>The port's shelves, the broker, the workshop, the spoils and the cargo.</summary>
    public MarketTunes Market { get; init; } = new();

    /// <summary>What a flown sortie runs on: its opposition, sites, gang flight, pickups and hulls.</summary>
    public SortieTunes Sortie { get; init; } = new();

    /// <summary>Cash a new career starts with, in dollars.</summary>
    public int StartingCash { get; init; } = 6000;

    /// <summary>The moneylender's loan a new career starts owing.</summary>
    public int StartingDebt { get; init; } = 25000;

    /// <summary>The weekly instalment paid off the debt, capped at what is still owed.</summary>
    public int DebtInstalment { get; init; } = 1000;

    /// <summary>Interest added to the debt each payday, in percent of what is owed.</summary>
    public double WeeklyInterestPercent { get; init; } = 2.0;

    /// <summary>The band a recruit rolls each skill in, wider than the starting crew's so better and
    /// worse hands come along.</summary>
    public (int Min, int Max) RecruitSkill { get; init; } = (1, 7);

    /// <summary>The morale each payday for each crew quarters level above 1. Provisional, the user to confirm.</summary>
    public int MoralePerQuartersLevel { get; init; } = 1;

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

    /// <summary>Rating points a Gunslinger adds to its DeadEye, the aim cone, so it hits more.</summary>
    public int GunslingerDeadEyeBonus { get; init; } = 2;

    /// <summary>Rating points a Gunslinger adds to its QuickDraw, the cone it opens fire in. It takes
    /// more oblique shots, so it spends more rounds and rolls its rockets more often.</summary>
    public int GunslingerQuickDrawBonus { get; init; } = 2;

    /// <summary>The machine shop's multiplier on the mechanics' daily hours per level; the port's crew is unaffected.</summary>
    public IReadOnlyList<double> MachineShopFactors { get; init; } = new[] { 1.0, 1.25, 1.5 };

    /// <summary>The share of the base fee one negotiated Fee point adds. Provisional, the user to confirm.</summary>
    public double NegotiatedFeeShare { get; init; } = 0.10;

    /// <summary>The salvage picks one negotiated Salvage point adds to the skulls' picks. Provisional,
    /// the user to confirm.</summary>
    public int NegotiatedSalvagePicks { get; init; } = 1;

    /// <summary>The share of a sortie's stock fired and repairs one negotiated Expenses point has the
    /// employer pay, capped at all. Provisional, the user to confirm.</summary>
    public double NegotiatedExpensesShare { get; init; } = 0.25;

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

    /// <summary>The chance a contract carries a hidden ambush, and the skulls it adds once revealed.
    /// Provisional, the user to confirm.</summary>
    public double ContractAmbushChance { get; init; } = 0.20;

    public int AmbushThreatShift { get; init; } = 1;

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

    /// <summary>A captive's ransom per contract skull: a prize's crew, and its captain, a pilot
    /// (full-board decision 4). Provisional, the user to confirm.</summary>
    public int CaptiveCrewRansom { get; init; } = 500;

    public int CaptivePilotRansom { get; init; } = 2000;

    /// <summary>A rolled ace's four skills, each drawn in this band (full-board decision 9), the chance
    /// it holds a trait, and that trait. Provisional, the user to confirm.</summary>
    public (int Min, int Max) AceSkill { get; init; } = (7, 9);

    public double AceTraitChance { get; init; } = 0.5;

    public PilotTraits AceTrait { get; init; } = PilotTraits.Gunslinger;

    /// <summary>The chance a contract against a gang's planes brings its ally's flight in, on the enemy team. Provisional, the user to confirm.</summary>
    public double AllyJoinChance { get; init; } = 0.5;

    /// <summary>How far beyond the sortie's centre, away from the flight's start, an ally's flight comes in: past the
    /// pirate hunters' <see cref="StartDistance"/>. Provisional, the user to confirm.</summary>
    public float AllyDistance { get; init; } = 4000f;

    /// <summary>A captured rival ace's ransom over a captured pilot's. Provisional, the user to confirm.</summary>
    public int AceRansomFactor { get; init; } = 3;

    /// <summary>A recruited captive's starting morale, below <see cref="CrewTunes.LowMoraleLine"/> so a turned prisoner flies a step
    /// lower until it settles in. Provisional, the user to confirm.</summary>
    public int CaptiveRecruitMorale { get; init; } = 25;

    /// <summary>The shipyard's price to mend wrecked gas cells. The mechanic charges the in-house share of it when done.</summary>
    public int GasCellsRepairCost { get; init; } = 3000;

    /// <summary>Work hours mending wrecked gas cells takes the mechanic, a job in the queue.</summary>
    public int GasCellsShopHours { get; init; } = 24;

    /// <summary>The share of each armour zone a starting plane has lost, so the gang starts worn.</summary>
    public double StartingWear { get; init; } = 0.25;

    /// <summary>Dollars per armour unit restored. The hangar sells new armour at four dollars a unit.</summary>
    public int RepairCostPerUnit { get; init; } = 5;

    /// <summary>A damaged part's repair as a share of its hangar price.</summary>
    public double PartRepairShare { get; init; } = 0.5;

    /// <summary>The share of the yard's price an in-house fix costs: the gang pays its own hands.</summary>
    public double InHouseRepairShare { get; init; } = 0.75;

    /// <summary>The share of any repair price a plane pays whose last pilot is Careful (wingmen-market decision 2).</summary>
    public double CarefulRepairShare { get; init; } = 0.8;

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

    /// <summary>TUNE. #478: the share of the board's offers of a pirate gang's job a pirate gang hires for
    /// (<see cref="ContractBoard.PirateStream"/>). A militia or broker offer still draws gangs too. Provisional, the user to confirm.</summary>
    public double PirateEmployerChance { get; init; } = 0.25;

    /// <summary>Negotiation points the employer's tier adds to the radio room's, never below none. Provisional, the user to confirm.</summary>
    public IReadOnlyList<int> StandingNegotiationPoints { get; init; } = new[] { -2, -1, 0, 1, 2 };

    /// <summary>The factor on an offer's fee by its employer's tier: a disliked faction still offers work, for less.
    /// Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> StandingFeeFactors { get; init; } = new[] { 0.7, 0.85, 1.0, 1.0, 1.0 };

    /// <summary>The factor on a port shelf's and market's weekly stock by its owner's tier. Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> StandingStockFactors { get; init; } = new[] { 1.0, 1.0, 1.0, 1.5, 1.5 };

    /// <summary>The chance a trusted employer's offer brings a support flight (<see cref="Contract.Support"/>). Provisional, the user to confirm.</summary>
    public double SupportFlightChance { get; init; } = 0.25;

    /// <summary>B11: the chance bounty hunters join a sortie at heat <see cref="Heat.HuntersLine"/>, rising evenly to
    /// <see cref="HunterChanceAtMax"/> at <see cref="Heat.Max"/>. None while they have lost the trail. Provisional, the user to tune.</summary>
    public double HunterChanceAtLine { get; init; } = 0.10;

    /// <summary>The chance bounty hunters join a sortie at <see cref="Heat.Max"/>. Provisional, the user to tune.</summary>
    public double HunterChanceAtMax { get; init; } = 0.25;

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

    /// <summary>B13: the chance any offer a double-cross suits hides one (<see cref="ContractModifiers.Crosses"/>).
    /// Provisional, the user to confirm.</summary>
    public double DoubleCrossChance { get; init; } = 0.03;

    /// <summary>The chance a broker's offer adds to <see cref="DoubleCrossChance"/>. Provisional, the user to confirm.</summary>
    public double DoubleCrossBrokerChance { get; init; } = 0.1;

    /// <summary>The chance the employer's standing tier adds to <see cref="DoubleCrossChance"/>, hated first.
    /// Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> DoubleCrossTierChances { get; init; } = new[] { 0.2, 0.1, 0.0, 0.0, 0.0 };

    /// <summary>The share of the contract's opposition budget the employer's flight is bought with. Provisional, the user to confirm.</summary>
    public double DoubleCrossBudgetShare { get; init; } = 0.5;

    /// <summary>What a double-cross takes off the employer's standing, in place of the met contract's
    /// <see cref="HeatTunes.StandingGain"/>. Provisional, the user to confirm.</summary>
    public int DoubleCrossStandingLoss { get; init; } = 15;

    /// <summary>Fee band per threat rating, index 0 for one skull: the lowest and highest fee. Set
    /// against the simulated economy's curve (<c>CareerSimulationTests</c>).</summary>
    public IReadOnlyList<(int Min, int Max)> FeeBands { get; init; } = new[]
    {
        (1100, 1900), (2200, 3800), (3700, 6000), (5600, 9000), (7500, 12000),
    };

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

    /// <summary>TUNE. The share of strikes that leave a loose crate to hook (<see cref="MissionGenerator.WithCrate"/>, D31).
    /// Provisional, the user to confirm.</summary>
    public double CrateChance { get; init; } = 0.3;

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
    /// between the two. Provisional, retuned after the user's run.</summary>
    public (float Min, float Max) ReconNetOffset { get; init; } = (1500f, 2000f);

    /// <summary>TUNE. B12: the share of a broker's board offers a smuggling run takes (<see cref="ContractBoard.SmuggleStream"/>), and how
    /// many checkpoints one names, the last the drop. Provisional, the user to confirm.</summary>
    public double SmuggleChance { get; init; } = 0.1;

    public (int Min, int Max) SmuggleCheckpoints { get; init; } = (3, 4);

    /// <summary>TUNE. A smuggling run's ceiling over the built ground under the plane, metres, and the seconds a plane may stay
    /// over it unseen. Provisional, the user to confirm.</summary>
    public float SmuggleCeiling { get; init; } = 120f;

    public float SmuggleGrace { get; init; } = 3f;

    /// <summary>TUNE. A smuggling run's clock: its route's length at <see cref="SmuggleCruise"/> m/s plus <see cref="SmuggleSlack"/>
    /// seconds (<see cref="MissionGenerator.SmuggleClock"/>). Provisional, the user to confirm.</summary>
    public float SmuggleCruise { get; init; } = 60f;

    public float SmuggleSlack { get; init; } = 60f;

    /// <summary>TUNE. The share of a smuggling run's fee each alert cuts, and the least share it pays (<see cref="SmugglePay"/>).
    /// Provisional, the user to confirm.</summary>
    public double SmuggleAlertCut { get; init; } = 0.2;

    public double SmugglePayFloor { get; init; } = 0.4;

    /// <summary>TUNE. A smuggling run's fee over the board's band, above every other job's. Under 1.5, since a threat 3 run at 1.5
    /// would match a Legends mission's 9,000 (CareerLegendsTests). Provisional, the user to confirm.</summary>
    public double SmugglingFeeFactor { get; init; } = 1.45;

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

    /// <summary>Days a downed wingman's rescue stays on the moored board after the sortie's days. Provisional, the user to confirm.</summary>
    public int RescueExpiryDays { get; init; } = 4;

    /// <summary>The most days a downed wingman waits from the day he went down, his rescue offered or taken. Past it he
    /// leaves the crew and his rescue is withdrawn (<see cref="Jobs.LoseUnrescued"/>). Provisional, the user to confirm.</summary>
    public int RescueMaxDays { get; init; } = 7;

    /// <summary>The chance a wingman who bailed out behind the lines is offered a rescue at all (<see cref="Jobs.RescueOfferStream"/>);
    /// without one he leaves the crew. Provisional, the user to confirm.</summary>
    public double RescueOfferChance { get; init; } = 0.2;

    /// <summary>Seconds the pickup waits stopped on the ground. Provisional, the user to confirm.</summary>
    public float RescueWaitSeconds { get; init; } = 20f;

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

    /// <summary>The share of the fee each secondary objective met adds.</summary>
    public double SecondaryBonusShare { get; init; } = 0.25;

    /// <summary>Days a sortie takes, travel to the area and back included.</summary>
    public int SortieDays { get; init; } = 2;

    /// <summary>The lowest altitude, in metres, the gang's zeppelin holds at its mooring, so the
    /// trapeze and the cargo bay launch clear of the ground. Provisional, the user to confirm.</summary>
    public float MooringMinAltitude { get; init; } = 400f;

    /// <summary>The ferry fee per plane flown and per skull of threat (zeppelin-travel decision 30), on a near sortie
    /// that ends other than on the hook. Threat 1 pays $50 a plane, threat 5 $250.</summary>
    public int FerryFeePerThreat { get; init; } = 50;

    /// <summary>Seconds a downed captain is offered the relaunch before the sortie ends (zeppelin-travel
    /// decision 15). Provisional, the user to confirm.</summary>
    public float RelaunchWaitSeconds { get; init; } = 10f;

    /// <summary>The share of the cash raiders plunder when a base defence is lost (zeppelin-travel decision 17).
    /// Provisional, the user to confirm.</summary>
    public double DefencePlunderShare { get; init; } = 0.25;

    /// <summary>Metres from the mooring toward the first wave the hunt's navy hull holds at (B15). That is clear of
    /// the gang's hull. Provisional, the user to confirm.</summary>
    public float HuntStandoff { get; init; } = 1000f;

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

    /// <summary>A boarded cargo raid's crates past the assault's <see cref="SortieTunes.PrizeZeppelinCrates"/>, per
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

    /// <summary>The heat the law's hunt beaten takes off (every raider down), so the next payday raises none. Provisional, the user to tune.</summary>
    public int HeatHuntBeaten { get; init; } = 20;

    /// <summary>The share of a contract's heat one No questions point cuts, never below none.</summary>
    public double NoQuestionsHeatCut { get; init; } = 0.25;

    /// <summary>The fame the gang needs before a port's board offers its world's Instant Action presets as unique contracts
    /// (<see cref="UniqueContracts"/>). Provisional, the user to confirm.</summary>
    public int UniqueFameThreshold { get; init; } = 10;

    /// <summary>A unique contract's fee over the middle of its threat's band, after the job's own factor. Provisional, the user to confirm.</summary>
    public double UniqueFeeFactor { get; init; } = 1.5;

    /// <summary>The chance a board refresh with no unique offer standing and no preset left draws a scenario into the slot
    /// (<see cref="UniqueContracts.ScenarioAt"/>). Provisional, the user to confirm.</summary>
    public double ScenarioOfferChance { get; init; } = 0.25;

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

    /// <summary>How many times <see cref="HeatTunes.HeatDecayPerWeek"/> a Privateer's heat cools by.</summary>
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

    /// <summary>These tunes as a career started with <paramref name="options"/> runs on, called on base tunes once. The
    /// position sets the starting cash and debt and a Privateer's heat decay. The economy sets <see cref="FeeScale"/> and
    /// <see cref="CostScale"/>, and scales the costs the tunes hold, each rounded here. Pilot death off folds every
    /// Killed odds into BadlyHurt, so the same roll lands badly hurt. Ironman sets <see cref="CrewTunes.CaptainMortal"/>. Default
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
            FeeScale = fees,
            CostScale = costs,
            GasCellsRepairCost = Cost(GasCellsRepairCost),
            FerryFeePerThreat = Cost(FerryFeePerThreat),
            Heat = Heat with
            {
                HeatDecayPerWeek = options.Position == StartingPosition.Privateer ? Heat.HeatDecayPerWeek * PrivateerHeatDecayFactor : Heat.HeatDecayPerWeek,
                LawFeePerHeat = Cost(Heat.LawFeePerHeat),
            },
            Travel = Travel with
            {
                WeeklyUpkeep = Cost(Travel.WeeklyUpkeep),
                UpkeepPerModuleLevel = Cost(Travel.UpkeepPerModuleLevel),
                UpgradeCosts = Travel.UpgradeCosts.Select(Cost).ToArray(),
                ZeppelinClassPrices = Travel.ZeppelinClassPrices.ToDictionary(p => p.Key, p => Cost(p.Value)),
                ZeppelinWiresPrice = Cost(Travel.ZeppelinWiresPrice),
                FuelPerDay = Cost(Travel.FuelPerDay),
            },
            Crew = Crew with
            {
                BailedInjuryOdds = Odds(Crew.BailedInjuryOdds),
                BailedHeavyInjuryOdds = Odds(Crew.BailedHeavyInjuryOdds),
                RodeDownInjuryOdds = Odds(Crew.RodeDownInjuryOdds),
                RodeDownHeavyInjuryOdds = Odds(Crew.RodeDownHeavyInjuryOdds),
                CaptainMortal = options.Ironman && options.PilotDeath,
            },
        };
    }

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

    /// <summary>The share of its fee and <see cref="HeatTunes.ExhibitionFame"/> an exhibition pays for <paramref name="result"/>'s zones flown
    /// over its zones. A show with no zones pays all of it for a met primary, none without.</summary>
    public static double ExhibitionPay(SortieResult result) =>
        (result ?? throw new ArgumentNullException(nameof(result))).Zones <= 0 ? (result.PrimaryMet ? 1.0 : 0.0) : Math.Clamp((double)result.ZonesFlown / result.Zones, 0.0, 1.0);

    /// <summary><paramref name="region"/>'s threat floor, one to five skulls; 1 for a region the tunes omit.</summary>
    public int ThreatFloorOf(CareerRegion region) => Math.Clamp(ThreatFloors.TryGetValue(region, out int floor) ? floor : 1, 1, 5);

    /// <summary>Whether a <paramref name="kind"/> bonus suits a <paramref name="job"/> contract (<see cref="BonusJobs"/>).
    /// A duel's hit rate takes the weapon kill's place (full-board decision 15); a base defence, paying no fee, carries none.
    /// An escort's timed primary and a train's run leave no finish time to beat.</summary>
    public bool BonusSuits(BonusKind kind, JobType job) =>
        job != JobType.Defence
        && !(kind == BonusKind.WeaponKill && job == JobType.Duel)
        && !(kind == BonusKind.UnderTime && job is JobType.Escort or JobType.TrainDefence)
        && (!BonusJobs.TryGetValue(kind, out var jobs) || jobs.Contains(job));
}
