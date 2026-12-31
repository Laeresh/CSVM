using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Session.World;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>The zeppelin's nine modules (zeppelin-travel decision 10, phase 4's last three). A save keys each
/// by name, so a later module appends and an older save reads it at level 1.</summary>
public enum ZeppelinModule
{
    /// <summary>Caps the planes the gang keeps.</summary>
    HangarDeck,

    /// <summary>Multiplies the mechanic's daily hours.</summary>
    MachineShop,

    /// <summary>Caps the crew aboard.</summary>
    CrewQuarters,

    /// <summary>A factor on the broadside in a base defence.</summary>
    GunDeck,

    /// <summary>A factor on the hull in a base defence; the cells can be wrecked.</summary>
    GasCells,

    /// <summary>Factors on a trip's days and its fuel per day.</summary>
    Engines,

    /// <summary>The contract's negotiation points, and with a radio operator aboard the most hidden
    /// items the board reveals.</summary>
    RadioRoom,

    /// <summary>Caps the crates of cargo the gang carries.</summary>
    CargoHold,

    /// <summary>Caps the captives held for ransom.</summary>
    Brig,
}

/// <summary>What the shipyard is doing to the zeppelin: <see cref="Module"/> raised a level, or with
/// <see cref="Repair"/> the wrecked gas cells mended, done when <see cref="DaysLeft"/> reaches 0.</summary>
public readonly record struct YardWork(ZeppelinModule Module, int DaysLeft, bool Repair = false);

/// <summary>
/// The gang's zeppelin, owned by <see cref="CareerState"/> as <c>Zeppelin</c>. It holds its class, each module's level,
/// 1 to <see cref="MaxLevel"/>, the shipyard's work in progress and whether the gas cells are wrecked. It
/// reads what each level does from <see cref="CareerTunes"/>'s per-level rows, scaled by the class's figures over
/// <see cref="TravelTunes.ZeppelinBaseClass"/>'s. It prices and refuses the shipyard's work and classes. The hub's day
/// loop calls <see cref="WorkShipyard"/> each day spent in port.
/// </summary>
public sealed class Zeppelin
{
    public const int MaxLevel = 3;

    private readonly int[] _levels = Enumerable.Repeat(1, Enum.GetValues<ZeppelinModule>().Length).ToArray();
    private readonly CareerState _career;

    private string? _class;

    internal Zeppelin(CareerState career) => _career = career;

    /// <summary>The classes the shipyards sell between them, by price then name: every shipped class with a reserve, since the hangar
    /// deck's cap scales by it.</summary>
    public static IReadOnlyList<string> ClassesForSale =>
        ZeppelinCatalogue.Shipped.Classes.Values.Where(c => c.Reserve > 0)
            .OrderBy(c => c.Price ?? CareerTunes.Default.Travel.ZeppelinClassPrices.GetValueOrDefault(c.SizeClass)).ThenBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => c.Name).ToList();

    /// <summary>The liveries the gang's hull may wear: its own, then every faction of the table that has paint. A faction's
    /// livery brings its kind's pattern mask, its colours and its logo.</summary>
    public static IReadOnlyList<Faction> Liveries =>
        Factions.Shipped.All.Where(f => f.Livery != null || f.Paint != null).Prepend(CargoHull.Gang).ToList();

    /// <summary>The classes the moored port's shipyard sells this week, in <see cref="ClassesForSale"/>'s order, never the gang's
    /// own. Empty under way or without a shipyard. Drawn from the port's seed and the week, so the save keeps none of it.</summary>
    public IReadOnlyList<string> ClassesOnOffer
    {
        get
        {
            var voyage = _career.Voyage;
            if (voyage.Held != null || !voyage.Moored.Shipyard)
            {
                return Array.Empty<string>();
            }

            var dice = CareerDice.For(voyage.PortAt(voyage.Moored.Id)!.Seed, "shipyard", _career.Week);
            var offer = ClassesForSale.Select((name, i) => (name, Draw: dice.Next(i))).Where(c => c.name != Class)
                .OrderBy(c => c.Draw).Take(Tunes.Travel.ShipyardClasses).Select(c => c.name).ToHashSet();
            return ClassesForSale.Where(offer.Contains).ToList();
        }
    }

    /// <summary>The gang's zeppelin class, a shipped class's name, <see cref="TravelTunes.ZeppelinBaseClass"/> until one is bought.</summary>
    public string Class
    {
        get => _class ?? Tunes.Travel.ZeppelinBaseClass;
        internal set => _class = value;
    }

    /// <summary>The ship's name, <see cref="ShipNames.Gang"/> until the player gives it one. It stays with the gang whatever class it buys.</summary>
    public string Name { get; private set; } = ShipNames.Gang;

    /// <summary>The id of the faction whose livery the gang's hull wears, one of <see cref="Liveries"/>; the gang's own until one is picked.</summary>
    public string Livery { get; internal set; } = CargoHull.Gang.Id;

    /// <summary>The paint job the gang's hull wears, one of <see cref="PaintJobs"/>; null for the livery's default.</summary>
    public string? Paint { get; internal set; }

    /// <summary>The paint jobs the gang's hull may wear: its class's for its livery's owner kind, empty where the kind has one.</summary>
    public IReadOnlyList<string> PaintJobs =>
        Figures.PaintJobs.GetValueOrDefault(CargoHull.KindOf(CargoHull.Wearing(Livery))) is { Count: > 1 } jobs ? jobs.Select(j => j.Name!).ToList() : Array.Empty<string>();

    /// <summary>The stock decal the gang chose for its hull's logo, an index into the fifty; null for none chosen.</summary>
    public int? LogoDecal { get; private set; }

    /// <summary>The own picture the gang chose for its hull's logo (<see cref="DecalPixels"/>); null for none. With neither
    /// this nor <see cref="LogoDecal"/> the hull wears its livery's logo.</summary>
    public byte[]? LogoPicture { get; private set; }

    /// <summary>Whether strafe wires are strung around the gang's hull, bought once whatever its class.</summary>
    public bool Wires { get; internal set; }

    /// <summary>The shipyard's work in progress, or null.</summary>
    public YardWork? Work { get; internal set; }

    /// <summary>Whether the shipyard is at work, which keeps the zeppelin from travelling (zeppelin-travel decision 11).</summary>
    public bool InYard => Work != null;

    /// <summary>Whether the gas cells are wrecked, slowing travel until repaired (zeppelin-travel decision 17).</summary>
    public bool GasCellsWrecked { get; internal set; }

    /// <summary>The levels above 1 summed over every module, which the upkeep charges.</summary>
    public int LevelsAboveFirst => _levels.Sum(l => l - 1);

    /// <summary>The most planes the hangar deck keeps; buying or picking an airframe past it is refused.</summary>
    public int HangarDeckCap => HangarDeckCapAt(Level(ZeppelinModule.HangarDeck));

    /// <summary>The most crew the quarters hold, the captain counted; hiring past it is refused.</summary>
    public int CrewQuartersCap => AtLevel(Tunes.Travel.CrewQuartersCaps, ZeppelinModule.CrewQuarters);

    /// <summary>The weekly upkeep: the tunes' share of the class's price, and their amount per module level above 1.</summary>
    public int WeeklyUpkeep => (int)Math.Round(ClassPrice(Class) * Tunes.Travel.ZeppelinUpkeepShare, MidpointRounding.AwayFromZero)
        + (Tunes.Travel.UpkeepPerModuleLevel * LevelsAboveFirst);

    /// <summary>The factor on a trip's days: the engines' level, times the wrecked cells' slowdown.</summary>
    public double TravelDaysFactor =>
        EngineDaysFactorAt(Level(ZeppelinModule.Engines)) * (GasCellsWrecked ? Tunes.Travel.WreckedCellsDaysFactor : 1.0);

    /// <summary>The engines' factor on a trip's fuel per day.</summary>
    public double FuelPerDayFactor => AtLevel(Tunes.Travel.EngineFuelFactors, ZeppelinModule.Engines);

    /// <summary>The gun deck's factor on the broadside; the base defence decides what it multiplies.</summary>
    public double GunDeckFactor => AtLevel(Tunes.Travel.GunDeckFactors, ZeppelinModule.GunDeck);

    /// <summary>The gas cells' factor on the hull; the base defence decides what it multiplies.</summary>
    public double GasCellsHullFactor => AtLevel(Tunes.Travel.GasCellsHullFactors, ZeppelinModule.GasCells);

    /// <summary>The gas cells' self-sealing in hp a second, 0 below level 3; the base defence applies it.</summary>
    public double GasCellsSealRate => AtLevel(Tunes.Travel.GasCellsSealRates, ZeppelinModule.GasCells);

    /// <summary>The most crates the cargo hold carries.</summary>
    public int CargoHoldCap => CargoHoldCapAt(Level(ZeppelinModule.CargoHold));

    /// <summary>The most captives the brig holds.</summary>
    public int BrigCap => AtLevel(Tunes.Travel.BrigCaps, ZeppelinModule.Brig);

    /// <summary>The negotiation points the radio room gives every contract (full-board decisions 2, 7); a contract's
    /// own are <see cref="Jobs.NegotiationPointsFor"/>.</summary>
    public int NegotiationPoints => AtLevel(Tunes.Travel.RadioRoomNegotiationPoints, ZeppelinModule.RadioRoom);

    private CareerTunes Tunes => _career.Tunes;

    private ZeppelinClass Figures => ZeppelinCatalogue.Shipped.Classes[Class];

    private ZeppelinClass Base => ZeppelinCatalogue.Shipped.Classes[Tunes.Travel.ZeppelinBaseClass];

    public int Level(ZeppelinModule module) => _levels[(int)module];

    /// <summary>The hangar deck's cap at <paramref name="level"/>: the tunes' row times the class's reserve over the base class's.</summary>
    public int HangarDeckCapAt(int level) => Scaled(CareerTunes.AtLevel(Tunes.Travel.HangarDeckCaps, level), Figures.Reserve / (double)Base.Reserve);

    /// <summary>The cargo hold's cap at <paramref name="level"/>: the tunes' row times the class's lift over the base class's.</summary>
    public int CargoHoldCapAt(int level) => Scaled(CareerTunes.AtLevel(Tunes.Travel.CargoHoldCaps, level), Figures.LiftTons / (double)Base.LiftTons);

    /// <summary>The engines' factor on a trip's days at <paramref name="level"/>: the tunes' row times the base class's top
    /// speed over the class's.</summary>
    public double EngineDaysFactorAt(int level) => CareerTunes.AtLevel(Tunes.Travel.EngineDaysFactors, level) * (Base.MaxSpeed / (double)Figures.MaxSpeed);

    /// <summary>The shipyard's price of class <paramref name="name"/>, by its size class.</summary>
    public int ClassPrice(string name) => ZeppelinCatalogue.Shipped.Classes[name] is var cls && cls.Price is { } price
        ? (int)Math.Round(price * Tunes.CostScale, MidpointRounding.AwayFromZero) : Tunes.Travel.ZeppelinClassPrices[cls.SizeClass];

    /// <summary>Why <see cref="BuyClass"/> refuses <paramref name="name"/>, or null when it takes it.</summary>
    public string? ClassRefusal(string name) => name == Class ? Lines.Text("career_zeppelin.owned") : YardRefusal(ClassPrice(name));

    /// <summary>Pays <see cref="ClassPrice"/> and makes <paramref name="name"/> the gang's class at once, every module keeping its
    /// level. Refused, changing nothing, for any <see cref="ClassRefusal"/> or a class not among <see cref="ClassesOnOffer"/>.</summary>
    public bool BuyClass(string name)
    {
        if (ClassRefusal(name) != null || !ClassesOnOffer.Contains(name))
        {
            return false;
        }

        Pay(LedgerCategory.Fitting, ClassPrice(name), FormattableString.Invariant($"{name} zeppelin"));
        Class = name;
        return true;
    }

    /// <summary>Names the ship <paramref name="name"/> as <see cref="ShipNames.Clean"/> leaves it; a name with nothing left goes back to
    /// <see cref="ShipNames.Gang"/>. False when that is its name already.</summary>
    public bool Rename(string? name)
    {
        string was = Name;
        Name = ShipNames.Clean(name) ?? ShipNames.Gang;
        return Name != was;
    }

    /// <summary>Makes stock decal <paramref name="decal"/> or the own picture <paramref name="picture"/> the hull's logo, free of
    /// charge; neither goes back to the livery's own. It is the gang's mark, so no other livery or class takes it off.
    /// False, changing nothing, for the logo worn already, an index off the sheet or a picture of another size.</summary>
    public bool PickLogo(int? decal, byte[]? picture = null)
    {
        if (decal is < 0 or >= Flight.Hangar.HangarPaintTables.DecalCount || picture is { Length: not DecalPixels.Bytes })
        {
            return false;
        }

        picture = picture == null ? null : DecalPixels.Shared(picture);
        if ((decal, picture) == (LogoDecal, LogoPicture))
        {
            return false;
        }

        (LogoDecal, LogoPicture) = (picture == null ? decal : null, picture);
        return true;
    }

    /// <summary>Makes <paramref name="id"/>'s livery the hull's, free of charge. False, changing nothing, for an id
    /// <see cref="Liveries"/> lacks.</summary>
    public bool PickLivery(string id)
    {
        if (Liveries.All(f => f.Id != id))
        {
            return false;
        }

        (Livery, Paint) = (id, id == Livery ? Paint : null);
        return true;
    }

    /// <summary>Paints the hull in paint job <paramref name="name"/>, free of charge. False, changing nothing, for a name
    /// <see cref="PaintJobs"/> lacks.</summary>
    public bool PickPaint(string name)
    {
        if (!PaintJobs.Contains(name))
        {
            return false;
        }

        Paint = name;
        return true;
    }

    /// <summary>Why <see cref="BuyWires"/> refuses, or null when it takes the job.</summary>
    public string? WiresRefusal() => Wires ? Lines.Text("career_zeppelin.owned") : YardRefusal(Tunes.Travel.ZeppelinWiresPrice);

    /// <summary>Pays <see cref="TravelTunes.ZeppelinWiresPrice"/> and strings the wires at once; they stay through a change of
    /// class. Refused, changing nothing, for any <see cref="WiresRefusal"/>.</summary>
    public bool BuyWires()
    {
        if (WiresRefusal() != null)
        {
            return false;
        }

        Pay(LedgerCategory.Fitting, Tunes.Travel.ZeppelinWiresPrice, "strafe wires");
        Wires = true;
        return true;
    }

    /// <summary>The shipyard's price and days to raise <paramref name="module"/> one level (zeppelin-travel decision 11).</summary>
    public (int Cost, int Days) UpgradeQuote(ZeppelinModule module)
    {
        int step = Math.Clamp(Level(module), 1, MaxLevel - 1) - 1;
        return (Tunes.Travel.UpgradeCosts[step], Tunes.Travel.UpgradeDays[step]);
    }

    /// <summary>Why <see cref="Upgrade"/> refuses <paramref name="module"/>, or null when it takes it.</summary>
    public string? UpgradeRefusal(ZeppelinModule module) =>
        Level(module) >= MaxLevel ? Lines.Text("career_zeppelin.at_its_top_level") : YardRefusal(UpgradeQuote(module).Cost);

    /// <summary>Pays <see cref="UpgradeQuote"/> and sets the moored shipyard raising <paramref name="module"/>
    /// a level, which applies when its days pass. The zeppelin cannot travel meanwhile; contracts still
    /// fly. Refused, changing nothing, for any <see cref="UpgradeRefusal"/>.</summary>
    public bool Upgrade(ZeppelinModule module)
    {
        if (UpgradeRefusal(module) != null)
        {
            return false;
        }

        var (cost, days) = UpgradeQuote(module);
        Pay(LedgerCategory.Fitting, cost, FormattableString.Invariant($"{module} to level {Level(module) + 1}"));
        Work = new YardWork(module, days);
        return true;
    }

    /// <summary>Why <see cref="RepairGasCells"/> refuses, or null when it takes the job.</summary>
    public string? GasCellsRepairRefusal() =>
        !GasCellsWrecked ? Lines.Text("career_zeppelin.the_gas_cells_are") : YardRefusal(Tunes.GasCellsRepairCost);

    /// <summary>Pays the shipyard to mend the wrecked gas cells over the tunes' days, taking them out of
    /// the mechanic's queue. It holds the shipyard as an upgrade does. Refused for any <see cref="GasCellsRepairRefusal"/>.</summary>
    public bool RepairGasCells()
    {
        if (GasCellsRepairRefusal() != null)
        {
            return false;
        }

        Pay(LedgerCategory.Repair, Tunes.GasCellsRepairCost, Workshop.GasCellsJob);
        _career.Workshop.DropGasCellsJob();
        Work = new YardWork(ZeppelinModule.GasCells, Tunes.Travel.GasCellsRepairDays, Repair: true);
        return true;
    }

    /// <summary>Sets <paramref name="module"/>'s level, clamped to 1 to <see cref="MaxLevel"/>; the store's and an upgrade's seam.</summary>
    internal void SetLevel(ZeppelinModule module, int level) => _levels[(int)module] = Math.Clamp(level, 1, MaxLevel);

    /// <summary>Wrecks the gas cells, which slows travel until repaired; the base defence's and an event's seam.</summary>
    internal void WreckGasCells() => GasCellsWrecked = true;

    /// <summary>The value <paramref name="row"/> of the tunes holds at <paramref name="module"/>'s level.</summary>
    internal T AtLevel<T>(IReadOnlyList<T> row, ZeppelinModule module) => CareerTunes.AtLevel(row, Level(module));

    /// <summary>One day of the shipyard's work; on its last the level rises or the cells are mended.</summary>
    internal void WorkShipyard()
    {
        if (Work is not { } work)
        {
            return;
        }

        Work = work.DaysLeft > 1 ? work with { DaysLeft = work.DaysLeft - 1 } : null;
        if (Work != null)
        {
            return;
        }

        if (work.Repair)
        {
            GasCellsWrecked = false;
        }
        else
        {
            SetLevel(work.Module, Level(work.Module) + 1);
        }
    }

    /// <summary>Why the shipyard refuses a job of <paramref name="cost"/>, or null: it takes one at a time, at a shipyard port,
    /// if cash covers it.</summary>
    internal string? YardRefusal(int cost) =>
        _career.Finished ? Lines.Text("career.the_career_is_over")
        : _career.Voyage.Held != null ? Lines.Text("career.the_zeppelin_is_under")
        : !_career.Voyage.Moored.Shipyard ? Lines.Text("career_zeppelin.no_shipyard_at_this")
        : InYard ? Lines.Text("career_zeppelin.the_shipyard_is_already")
        : !_career.Ledger.CanAfford(cost) ? Lines.Text("career.not_enough_cash")
        : null;

    // A per-level count scaled by a class's figure, rounded as the tunes' costs are.
    private static int Scaled(int count, double factor) => (int)Math.Round(count * factor, MidpointRounding.AwayFromZero);

    // The yard's charge; every caller refused a finished career first, as the hub's purchases do.
    private void Pay(LedgerCategory category, int amount, string note) => _career.Ledger.TrySpend(_career.Day, category, amount, note);
}
