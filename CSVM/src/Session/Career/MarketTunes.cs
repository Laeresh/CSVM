using System;
using System.Collections.Generic;

namespace CSVM.Session.Career;

/// <summary>The port's shelves, the broker, the workshop, the spoils and the cargo of <see cref="CareerTunes"/>, read as
/// <c>tunes.Market</c>. What the career's numbers are and where they come from stands on that type.</summary>
public sealed record MarketTunes
{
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

    /// <summary>A rival's grudge gain when the gang recruits its captured ace. Provisional, the user to confirm.</summary>
    public int CaptiveRecruitGrudge { get; init; } = 10;

    /// <summary>A released captive's standing gain with its faction and the gang's fame gain, and a released rival ace's
    /// grudge cut off its gang. Provisional, the user to confirm.</summary>
    public int CaptiveReleaseStanding { get; init; } = 5;

    public int CaptiveReleaseFame { get; init; } = 1;

    public int CaptiveReleaseGrudgeCut { get; init; } = 15;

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

    /// <summary>The share of every buy price the best fit quartermaster takes off per skill point.
    /// At skill 9 the gang buys at 82 % of the catalogue.</summary>
    public double QuartermasterBuyCutPerSkill { get; init; } = 0.02;

    /// <summary>The share the best fit quartermaster adds to every sell price per skill point. At
    /// skill 9 the port's 40 % becomes 49 %, still well under any buy.</summary>
    public double QuartermasterSellRisePerSkill { get; init; } = 0.025;

    /// <summary>The factor on every buy price by the moored port owner's tier. Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> StandingPriceFactors { get; init; } = new[] { 1.2, 1.2, 1.0, 0.9, 0.9, 0.9 };

    /// <summary>What a treasure is worth (<see cref="Treasure.Roll"/>), the user's 15 to 30 thousand dollars.</summary>
    public (int Min, int Max) TreasureValue { get; init; } = (15_000, 30_000);

    /// <summary>TUNE. What a buyer offers for a treasure, as a share of its value. Provisional, the user to confirm.</summary>
    public (double Min, double Max) TreasureOffer { get; init; } = (0.8, 1.25);

    /// <summary>TUNE. The chance a broker in port has found a buyer for a treasure aboard, on an arrival and on a payday
    /// (<see cref="Spoils.FindBuyer"/>). Provisional, the user to confirm.</summary>
    public double TreasureBuyerChance { get; init; } = 0.5;

    /// <summary>TUNE. The days before another buyer asks for a treasure the captain kept. Provisional, the user to confirm.</summary>
    public int TreasureAskDays { get; init; } = 56;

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

    /// <summary>The work hours a day of a mechanic of <paramref name="skill"/>, rounded to the hour.</summary>
    public int MechanicHoursFor(int skill) => (int)Math.Round(
        MechanicHours.AtZero + ((MechanicHours.AtNine - MechanicHours.AtZero) * Math.Clamp(skill, 0, CrewMember.MaxSkill) / (double)CrewMember.MaxSkill),
        MidpointRounding.AwayFromZero);

    /// <summary>The price of one rocket of <paramref name="weaponId"/>.</summary>
    public int RocketPrice(string weaponId) =>
        RocketPrices.TryGetValue(weaponId, out int price) ? price : DefaultRocketPrice;

    /// <summary>The rockets in one rack of <paramref name="weaponId"/> (<see cref="RocketRacks"/>).</summary>
    public int RocketRack(string weaponId) =>
        RocketRacks.TryGetValue(weaponId, out int rack) ? rack : 1;
}
