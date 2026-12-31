using System.Collections.Generic;

namespace CSVM.Session.Career;

/// <summary>The gang's zeppelin, its trips and the events on the way of <see cref="CareerTunes"/>, read as
/// <c>tunes.Travel</c>. What the career's numbers are and where they come from stands on that type.</summary>
public sealed record TravelTunes
{
    /// <summary>TUNE. The zeppelin's weekly upkeep with every module at level 1, as a share of its class's shipyard price.</summary>
    public double ZeppelinUpkeepShare { get; init; } = 0.02;

    /// <summary>The upkeep each module level above 1 adds a week (zeppelin-travel decision 11).</summary>
    public int UpkeepPerModuleLevel { get; init; } = 150;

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

    /// <summary>The gun deck's factor on the turrets' rate of fire per level, which the base defence applies.</summary>
    public IReadOnlyList<double> GunDeckFactors { get; init; } = new[] { 1.0, 1.35, 1.7 };

    /// <summary>The gas cells' factor on the gas bags' hp per level, which the base defence applies
    /// (zeppelin-travel decision 32). A 120 hp bag at x1.75 stands 210 hp, so it survives one torpedo's 200.</summary>
    public IReadOnlyList<double> GasCellsHullFactors { get; init; } = new[] { 1.0, 1.75, 1.75 };

    /// <summary>The gas cells' self-sealing per level in hp a second, 0 for none (zeppelin-travel decision 32). A
    /// damaged bag that has not burst regains hp up to its scaled maximum. Provisional, the user to confirm.</summary>
    public IReadOnlyList<double> GasCellsSealRates { get; init; } = new[] { 0.0, 0.0, 10.0 };

    /// <summary>The engines' factor on a trip's days, and on its fuel per day, per level.</summary>
    public IReadOnlyList<double> EngineDaysFactors { get; init; } = new[] { 1.0, 0.85, 0.7 };

    public IReadOnlyList<double> EngineFuelFactors { get; init; } = new[] { 1.0, 1.15, 1.3 };

    /// <summary>A contract's negotiation points per radio room level: 2, and 1 more per level above 1
    /// (full-board decision 2).</summary>
    public IReadOnlyList<int> RadioRoomNegotiationPoints { get; init; } = new[] { 2, 3, 4 };

    /// <summary>The most crates the cargo hold carries, and the most captives the brig holds, per
    /// level (full-board decisions 8, 4). The brig's row is provisional, the user to confirm.</summary>
    public IReadOnlyList<int> CargoHoldCaps { get; init; } = new[] { 4, 8, 14 };

    public IReadOnlyList<int> BrigCaps { get; init; } = new[] { 2, 4, 8 };

    /// <summary>The factor on a trip's days while the gas cells are wrecked: half speed (zeppelin-travel decision 17).</summary>
    public double WreckedCellsDaysFactor { get; init; } = 2.0;

    /// <summary>The days the shipyard takes to mend wrecked gas cells.</summary>
    public int GasCellsRepairDays { get; init; } = 3;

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

    /// <summary>A port whose owner's standing is below this refuses the zeppelin a mooring. Provisional, the user to confirm.</summary>
    public int MooringRefusedBelow { get; init; } = -50;

    // A6: how often an event fires (CareerEvents). Every value is provisional, the user to confirm.

    /// <summary>The chance an event fires at each trigger: on arrival, at a payday spent moored and on a trip. A trigger
    /// missing from the map never fires, so an empty map switches events off (<see cref="CareerTunes.Quiet"/>).</summary>
    public IReadOnlyDictionary<EventTrigger, double> EventChances { get; init; } = new Dictionary<EventTrigger, double>
    {
        [EventTrigger.Arrival] = 0.3,
        [EventTrigger.Payday] = 0.25,
        [EventTrigger.Trip] = 0.3,
    };
}
