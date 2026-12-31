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

    /// <summary>The defaults with every event switched off, for a test's career that must not be blocked by one
    /// it did not ask for. Every offer is <see cref="Paid"/> work. Tunes are not saved, so a loaded career runs on <see cref="Default"/> for its options.</summary>
    public static CareerTunes Quiet { get; } =
        new CareerTunes { Travel = new() { EventChances = new Dictionary<EventTrigger, double>() }, Contracts = new() { Collectors = false } }.Paid();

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

    /// <summary>What the board offers and pays, and what a mission is generated and briefed from.</summary>
    public ContractTunes Contracts { get; init; } = new();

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

    /// <summary>The sortie second a mutiny's deserters still flying get away with their planes. Provisional, the user to confirm.</summary>
    public float DeserterEscapeSeconds { get; init; } = 240f;

    /// <summary>The studio's pay for its camera plane kept flying to a met primary, as a share of the contract's fee. Provisional, the user to confirm.</summary>
    public double CameraPlaneFeeShare { get; init; } = 0.5;

    /// <summary>Rating points a Gunslinger adds to its DeadEye, the aim cone, so it hits more.</summary>
    public int GunslingerDeadEyeBonus { get; init; } = 2;

    /// <summary>Rating points a Gunslinger adds to its QuickDraw, the cone it opens fire in. It takes
    /// more oblique shots, so it spends more rounds and rolls its rockets more often.</summary>
    public int GunslingerQuickDrawBonus { get; init; } = 2;

    /// <summary>The machine shop's multiplier on the mechanics' daily hours per level; the port's crew is unaffected.</summary>
    public IReadOnlyList<double> MachineShopFactors { get; init; } = new[] { 1.0, 1.25, 1.5 };

    /// <summary>The most hidden items the board reveals per radio room level: none, one, all (full-board
    /// decisions 6, 7). It takes a fit operator of <see cref="RadioOperatorFullSkill"/> or better.</summary>
    public IReadOnlyList<int> RadioRoomReveals { get; init; } = new[] { 0, 1, RevealAll };

    /// <summary>The radio operator's skill from which the room's whole reveal is reached (full-board decision 7).</summary>
    public int RadioOperatorFullSkill { get; init; } = 5;

    /// <summary>A captive's ransom per contract skull: a prize's crew, and its captain, a pilot
    /// (full-board decision 4). Provisional, the user to confirm.</summary>
    public int CaptiveCrewRansom { get; init; } = 500;

    public int CaptivePilotRansom { get; init; } = 2000;

    /// <summary>A rolled ace's four skills, each drawn in this band (full-board decision 9), the chance
    /// it holds a trait, and that trait. Provisional, the user to confirm.</summary>
    public (int Min, int Max) AceSkill { get; init; } = (7, 9);

    public double AceTraitChance { get; init; } = 0.5;

    public PilotTraits AceTrait { get; init; } = PilotTraits.Gunslinger;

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

    /// <summary>The factor on a port shelf's and market's weekly stock by its owner's tier. Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> StandingStockFactors { get; init; } = new[] { 1.0, 1.0, 1.0, 1.5, 1.5, 1.5 };

    /// <summary>From this grudge a rival whose home is the contract's region may fly in as team 3, at a chance of its
    /// grudge over <see cref="Rival.MaxGrudge"/>. Provisional, the user to confirm.</summary>
    public int RivalGrudgeLine { get; init; } = 50;

    /// <summary>What a double-cross takes off the employer's standing, in place of the met contract's
    /// <see cref="HeatTunes.StandingGain"/>. Provisional, the user to confirm.</summary>
    public int DoubleCrossStandingLoss { get; init; } = 15;

    /// <summary>TUNE. A recon checkpoint's zone: its radius on the ground plane and its ceiling over the ground under its middle,
    /// metres. Passing it means flying inside both. Provisional, the user to confirm.</summary>
    public float CheckpointRadius { get; init; } = 400f;

    public float CheckpointCeiling { get; init; } = 150f;

    /// <summary>TUNE. How far, in metres on the ground plane, a recon flies from its last checkpoint to leave.</summary>
    public float ReconLeave { get; init; } = 2000f;

    /// <summary>TUNE. A smuggling run's ceiling over the built ground under the plane, metres, and the seconds a plane may stay
    /// over it unseen. Provisional, the user to confirm.</summary>
    public float SmuggleCeiling { get; init; } = 120f;

    public float SmuggleGrace { get; init; } = 3f;

    /// <summary>TUNE. The longest a train job's run lasts at <see cref="Train.Speed"/>: a longer route starts the train this far before
    /// its end. A route shorter than <see cref="TrainRunLeastMinutes"/> stays as it is. Provisional, the user to confirm.</summary>
    public float TrainRunMostMinutes { get; init; } = 8f;

    /// <summary>TUNE. The shortest run a train job aims for. A route cannot be lengthened, so one under it, down to
    /// <see cref="Train.ShortestRoute"/>, runs as it is. Provisional, the user to confirm.</summary>
    public float TrainRunLeastMinutes { get; init; } = 4f;

    /// <summary>Seconds the pickup waits stopped on the ground. Provisional, the user to confirm.</summary>
    public float RescueWaitSeconds { get; init; } = 20f;

    /// <summary>The AI rivals an air race seats after the wing. Provisional, the user to confirm.</summary>
    public int AirRaceRivals { get; init; } = 3;

    /// <summary>An air race's window in minutes. Provisional, the user to confirm.</summary>
    public int AirRaceMinutes { get; init; } = 5;

    /// <summary>The step the flight check moves an air race's stake by. Provisional, the user to confirm.</summary>
    public int AirRaceStakeStep { get; init; } = 500;

    /// <summary>The lowest altitude, in metres, the flight or an enemy starts at.</summary>
    public float MinStartAltitude { get; init; } = 300f;

    /// <summary>The radius, in metres, of the ring a strike's defenders start on. A defender with no target turns back past it
    /// and circles at it (<c>Opposition.StepRings</c>).</summary>
    public float DefenderRing { get; init; } = 800f;

    /// <summary>The share of the fee each secondary objective met adds.</summary>
    public double SecondaryBonusShare { get; init; } = 0.25;

    /// <summary>The lowest altitude, in metres, the gang's zeppelin holds at its mooring, so the
    /// trapeze and the cargo bay launch clear of the ground. Provisional, the user to confirm.</summary>
    public float MooringMinAltitude { get; init; } = 400f;

    /// <summary>The ferry fee per plane flown and per skull of threat (zeppelin-travel decision 30), on a near sortie
    /// that ends other than on the hook. Threat 1 pays $50 a plane, threat 5 $250.</summary>
    public int FerryFeePerThreat { get; init; } = 50;

    /// <summary>TUNE. A plane's weekly upkeep as a share of its <see cref="PlaneInstance.WholeValue"/> (<see cref="UpkeepOf"/>).</summary>
    public double PlaneUpkeepShare { get; init; } = 0.01;

    /// <summary>How many of the latest sorties the contract page's Expenses estimate averages.</summary>
    public int ExpensesEstimateSorties { get; init; } = 5;

    /// <summary>TUNE. The rations in one crate of each goods the crew can eat; a ration feeds one of the crew for a week. Both
    /// cost about 25 dollars a ration. The crew eats the first kind first.</summary>
    public IReadOnlyList<(GoodsKind Goods, int Rations)> CrateRations { get; init; } = new[] { (GoodsKind.Grain, 4), (GoodsKind.Cattle, 10) };

    /// <summary>TUNE. What a filled order, a treasure sold, a bought tip brought home or a met commission adds to the standing of the
    /// broker behind it. Provisional, the user to confirm.</summary>
    public int BrokerTrust { get; init; } = 3;

    /// <summary>Seconds a downed captain is offered the relaunch before the sortie ends (zeppelin-travel
    /// decision 15). Provisional, the user to confirm.</summary>
    public float RelaunchWaitSeconds { get; init; } = 10f;

    /// <summary>The seconds an escort's client hull must stay flying to meet its primary (phase 4 B14).
    /// Provisional, the user to confirm.</summary>
    public float EscortSeconds { get; init; } = 240f;

    /// <summary>A boarded cargo raid's crates past the assault's <see cref="SortieTunes.PrizeZeppelinCrates"/>, per
    /// contract skull (phase 4 B11). Provisional, the user to confirm.</summary>
    public int CargoRaidCratesPerThreat { get; init; } = 1;

    /// <summary>The heat the law's hunt beaten takes off (every raider down), so the next payday raises none. Provisional, the user to tune.</summary>
    public int HeatHuntBeaten { get; init; } = 20;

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

    /// <summary>These tunes with every offer a commission at its region's danger and no tip, for a board whose rolled job and threat must stand.</summary>
    public CareerTunes Paid() => this with { Contracts = Contracts with { CommissionShares = new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 1.0 }, CommissionThreats = null } };

    /// <summary>What <paramref name="plane"/> costs the gang each payday, flown or not.</summary>
    public int UpkeepOf(PlaneInstance plane) =>
        (int)Math.Round((plane ?? throw new ArgumentNullException(nameof(plane))).WholeValue * PlaneUpkeepShare * CostScale, MidpointRounding.AwayFromZero);

    /// <summary>The salvage points a contract of <paramref name="threat"/> skulls gives with <paramref name="negotiated"/>
    /// Salvage points spent on it.</summary>
    public int SalvagePoints(int threat, int negotiated = 0) =>
        AtLevel(Market.SalvageBasePoints, threat) + (Math.Max(0, negotiated) * AtLevel(Contracts.NegotiatedSalvagePoints, threat));

    /// <summary>A per-level row's value at module <paramref name="level"/>, clamped to the row.</summary>
    public static T AtLevel<T>(IReadOnlyList<T> row, int level) => row[Math.Clamp(level, 1, row.Count) - 1];

    /// <summary>The share of its fee and <see cref="HeatTunes.ExhibitionFame"/> an exhibition pays for <paramref name="result"/>'s zones flown
    /// over its zones. A show with no zones pays all of it for a met primary, none without.</summary>
    public static double ExhibitionPay(SortieResult result) =>
        (result ?? throw new ArgumentNullException(nameof(result))).Zones <= 0 ? (result.PrimaryMet ? 1.0 : 0.0) : Math.Clamp((double)result.ZonesFlown / result.Zones, 0.0, 1.0);

    /// <summary><paramref name="region"/>'s threat floor, one to five skulls; 1 for a region the tunes omit.</summary>
    public int ThreatFloorOf(CareerRegion region) => Math.Clamp(ThreatFloors.TryGetValue(region, out int floor) ? floor : 1, 1, 5);
}
