using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;

namespace CSVM.Session.Career;

/// <summary>
/// The port's trade, owned by <see cref="CareerState"/> as <c>Market</c>: the prices, the brokers and every
/// purchase and sale. Stock moves between the moored port's shelf and the hold, hangar deck and cargo hold. Every price
/// passes <see cref="BuyPrice"/> or <see cref="SellPrice"/>. The hub's payday calls <see cref="RollBrokers"/>.
/// </summary>
public sealed class Market
{
    private readonly CareerState _career;
    private readonly HashSet<string> _brokers = new(StringComparer.Ordinal);

    internal Market(CareerState career) => _career = career;

    /// <summary>Whether a broker is at the moored port this week, paying <see cref="CareerTunes.BrokerSellRate"/>
    /// for salvage-marked hold parts.</summary>
    public bool BrokerInPort => BrokerAt(_career.Voyage.Moored);

    private CareerTunes Tunes => _career.Tunes;

    private Hold Hold => _career.Hold;

    /// <summary>Whether a broker is at <paramref name="port"/> this week; C22's port page reads it.</summary>
    public bool BrokerAt(Port port) => _brokers.Contains((port ?? throw new ArgumentNullException(nameof(port))).Id);

    /// <summary>What the gang pays for something the catalogue prices at <paramref name="catalogue"/>,
    /// less the best fit quartermaster's cut by skill, times the moored port owner's <see cref="CareerTunes.StandingPriceFactors"/>.
    /// Every price at the port's shelf and market goes through here.</summary>
    public int BuyPrice(int catalogue) => (int)Math.Round(
        catalogue * (1 - (Tunes.QuartermasterBuyCutPerSkill * QuartermasterSkill())) * Tunes.StandingPriceFactors[_career.Standing.TierOf(_career.Voyage.Moored.Nation, Tunes)],
        MidpointRounding.AwayFromZero);

    /// <summary>What the port pays for something the catalogue prices at <paramref name="catalogue"/>:
    /// the tunes' sell rate, times their damaged share for a damaged part. The best fit quartermaster
    /// raises it by skill. A <paramref name="salvaged"/> part fetches the broker's rate while one is in
    /// port. Every sale goes through here.</summary>
    public int SellPrice(int catalogue, bool damaged = false, bool salvaged = false) => (int)Math.Round(
        catalogue * (salvaged && BrokerInPort ? Tunes.BrokerSellRate : Tunes.SellRate) * (damaged ? Tunes.DamagedSellShare : 1.0)
        * (1 + (Tunes.QuartermasterSellRisePerSkill * QuartermasterSkill())),
        MidpointRounding.AwayFromZero);

    /// <summary>Buys <paramref name="lots"/> lots of specialist rounds into the hold. Refused, changing
    /// nothing, when the shelf lacks them or cash cannot cover them.</summary>
    public bool BuyRounds(AmmoLine line, int lots)
    {
        var shelf = _career.Voyage.Shelf;
        if (lots <= 0 || lots > shelf.LotsOf(line)
            || !_career.Pay(LedgerCategory.Ammunition, lots * BuyPrice(PortShelf.LotPrice(line, Tunes)), Describe(line, lots * PortShelf.RoundsPerLot)))
        {
            return false;
        }

        shelf.TakeRounds(line, lots);
        Hold.AddRounds(line, lots * PortShelf.RoundsPerLot);
        return true;
    }

    /// <summary>Buys <paramref name="count"/> rockets into the hold, refused as <see cref="BuyRounds"/> is.</summary>
    public bool BuyRockets(string weaponId, int count)
    {
        var shelf = _career.Voyage.Shelf;
        if (count <= 0 || count > shelf.RocketsOf(weaponId)
            || !_career.Pay(LedgerCategory.Ammunition, count * BuyPrice(Tunes.RocketPrice(weaponId)), FormattableString.Invariant($"{count} x {weaponId}")))
        {
            return false;
        }

        shelf.TakeRockets(weaponId, count);
        Hold.AddRockets(weaponId, count);
        return true;
    }

    /// <summary>Buys a bare <paramref name="airframe"/> off the market into the gang's planes, named
    /// <paramref name="type"/> and the lowest number no plane carries. Null when refused as
    /// <see cref="BuyRounds"/> is, or with the hangar deck full.</summary>
    public PlaneInstance? BuyAirframe(int airframe, string type)
    {
        var shelf = _career.Voyage.Shelf;
        string name = _career.FreeName(type);
        if (_career.HangarFull || shelf.AirframesOf(airframe) == 0 || !_career.Pay(LedgerCategory.Market, BuyPrice(HangarEconomy.Airframes[airframe].Cost), name))
        {
            return null;
        }

        shelf.TakeAirframe(airframe);
        var plane = new PlaneInstance(CareerState.Bare(airframe, name));
        _career.AddPlane(plane);
        return plane;
    }

    /// <summary>Buys <paramref name="count"/> guns of <paramref name="calibre"/> into the hold,
    /// refused as <see cref="BuyRounds"/> is.</summary>
    public bool BuyGuns(int calibre, int count)
    {
        var shelf = _career.Voyage.Shelf;
        var guns = new GunStock(calibre);
        if (count <= 0 || count > shelf.GunsOf(calibre) || !_career.Pay(LedgerCategory.Market, count * BuyPrice(guns.CataloguePrice), Describe(guns, count)))
        {
            return false;
        }

        shelf.TakeGuns(calibre, count);
        Hold.AddGuns(guns, count);
        return true;
    }

    /// <summary>Buys one <paramref name="engine"/> into the hold, refused as <see cref="BuyRounds"/> is.</summary>
    public bool BuyEngine(EngineStock engine)
    {
        var shelf = _career.Voyage.Shelf;
        engine = engine.As(false);
        if (shelf.EnginesOf(engine) == 0 || !_career.Pay(LedgerCategory.Market, BuyPrice(engine.CataloguePrice), Describe(engine, 1)))
        {
            return false;
        }

        shelf.TakeEngine(engine);
        Hold.AddEngines(engine, 1);
        return true;
    }

    /// <summary>Sells <paramref name="lots"/> lots of specialist rounds out of the hold. Slug is
    /// never sold (decision 42); refused, too, when the hold lacks the rounds.</summary>
    public bool SellRounds(AmmoLine line, int lots)
    {
        if (line.Kind == AmmoKind.Slug || lots <= 0 || lots * PortShelf.RoundsPerLot > Hold.RoundsOf(line))
        {
            return false;
        }

        Hold.TakeRounds(line, lots * PortShelf.RoundsPerLot);
        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, lots * SellPrice(PortShelf.LotPrice(line, Tunes)), Describe(line, lots * PortShelf.RoundsPerLot));
        return true;
    }

    /// <summary>Sells <paramref name="count"/> rockets out of the hold as <see cref="SellGuns"/> does;
    /// refused when it lacks them.</summary>
    public bool SellRockets(string weaponId, int count)
    {
        if (count <= 0 || count > Hold.RocketsOf(weaponId))
        {
            return false;
        }

        int marked = Hold.SalvagedRocketsOf(weaponId);
        Hold.TakeRockets(weaponId, count, BrokerInPort);
        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, SalePrice(Tunes.RocketPrice(weaponId), false, count, marked - Hold.SalvagedRocketsOf(weaponId)), FormattableString.Invariant($"{count} x {weaponId}"));
        return true;
    }

    /// <summary>Sells <paramref name="count"/> loose guns out of the hold, a damaged one at the
    /// damaged price; refused when the hold lacks them. With a broker in port the salvage-marked go
    /// first, at the broker's rate; otherwise the unmarked go first, so the mark waits for a broker.</summary>
    public bool SellGuns(GunStock guns, int count)
    {
        if (count <= 0 || count > Hold.GunsOf(guns))
        {
            return false;
        }

        int marked = Hold.SalvagedGunsOf(guns);
        Hold.TakeGuns(guns, count, BrokerInPort);
        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, SalePrice(guns.CataloguePrice, guns.Damaged, count, marked - Hold.SalvagedGunsOf(guns)), Describe(guns, count));
        return true;
    }

    /// <summary>Sells one loose engine out of the hold, as <see cref="SellGuns"/> does.</summary>
    public bool SellEngine(EngineStock engine)
    {
        int marked = Hold.SalvagedEnginesOf(engine);
        if (Hold.TakeEngines(engine, 1, BrokerInPort) == 0)
        {
            return false;
        }

        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, SalePrice(engine.CataloguePrice, engine.Damaged, 1, marked - Hold.SalvagedEnginesOf(engine)), Describe(engine, 1));
        return true;
    }

    /// <summary>Whether <see cref="SellPlane"/> takes plane <paramref name="index"/>: another plane can fly.</summary>
    public bool CanSellPlane(int index) =>
        index >= 0 && index < _career.Planes.Count && _career.Planes.Where((_, i) => i != index).Any(p => p.CanFly);

    /// <summary>What the port pays for plane <paramref name="index"/> in <see cref="SellPlane"/>.</summary>
    public int PlaneSalePrice(int index) => SellPrice(_career.Planes[index].BareValue);

    /// <summary>
    /// Sells plane <paramref name="index"/>. Its engine and guns go to the hold first, damaged ones
    /// as damaged; the airframe sells with its hardpoints and the armour it still holds. Refused when
    /// no other plane could then fly, so a sale never grounds the gang. Later planes move down one index.
    /// </summary>
    public bool SellPlane(int index)
    {
        if (!CanSellPlane(index))
        {
            return false;
        }

        SellOff(_career.Planes[index]);
        return true;
    }

    /// <summary>One crate of <paramref name="kind"/> at the moored port (<see cref="Cargo.PortPrice"/>),
    /// raised as <see cref="SellPrice"/> raises a sale by the quartermaster's skill.</summary>
    public int CargoPrice(GoodsKind kind) => (int)Math.Round(
        Cargo.PortPrice(kind, _career.Voyage.Moored, Tunes) * (1 + (Tunes.QuartermasterSellRisePerSkill * QuartermasterSkill())),
        MidpointRounding.AwayFromZero);

    /// <summary>Sells <paramref name="count"/> crates of <paramref name="kind"/> out of the cargo hold at
    /// <see cref="CargoPrice"/>; refused when the hold lacks them.</summary>
    public bool SellCargo(GoodsKind kind, int count)
    {
        int held = _career.Spoils.Crates.GetValueOrDefault(kind);
        if (count <= 0 || count > held)
        {
            return false;
        }

        _career.Spoils.StowCrates(kind, -count);
        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, count * CargoPrice(kind), FormattableString.Invariant($"{count} x {kind} crate"));
        return true;
    }

    /// <summary>Whether a broker turns up at the port of <paramref name="portSeed"/> (<see cref="PortState.Seed"/>)
    /// for <paramref name="week"/>, at <see cref="CareerTunes.BrokerChance"/>. Pure in the seed and the week.</summary>
    internal static bool RollsBroker(ulong portSeed, int week, CareerTunes tunes) =>
        CareerDice.For(portSeed, "broker", week).Unit(0) < tunes.BrokerChance;

    /// <summary>Puts a broker at <paramref name="port"/> for this week; the store's seam.</summary>
    internal void RestoreBroker(Port port) => _brokers.Add(port.Id);

    /// <summary>Each port's restock rolls whether a broker is there this week: the hub's new career and its payday.</summary>
    internal void RollBrokers()
    {
        _brokers.Clear();
        _brokers.UnionWith(_career.Voyage.Ports.Where(p => RollsBroker(p.Seed, _career.Week, Tunes)).Select(p => p.Port.Id));
    }

    /// <summary>A plane's sale, the gang's or a found one. Its engine and guns go into the hold as they were, and the
    /// plane leaves the gang and the queue. The airframe sells at <see cref="SellPrice"/> of its bare value.</summary>
    internal void SellOff(PlaneInstance plane)
    {
        int price = SellPrice(plane.BareValue);
        for (int slot = 0; slot < CustomPlaneDef.GunSlots; slot++)
        {
            Hold.AddGun(plane.Build.Guns[slot], plane.DamagedParts.HasFlag(PlaneInstance.GunPart(slot)));
        }

        if (plane.Build.Engine != CustomPlaneDef.EngineNone)
        {
            Hold.AddEngines(EngineStock.Of(plane.Build.Airframe, plane.Build.Engine, plane.DamagedParts.HasFlag(PlaneParts.Engine)), 1);
        }

        _career.RemovePlane(plane);
        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, price, plane.Build.Name);
    }

    private static string Describe(AmmoLine line, int rounds) =>
        FormattableString.Invariant($"{rounds} x .{(line.Calibre + 3) * 10} {line.Kind}");

    private static string Describe(GunStock guns, int count) =>
        FormattableString.Invariant($"{count} x .{HangarEconomy.Calibre(guns.Calibre)} gun{(guns.Damaged ? ", damaged" : string.Empty)}");

    private static string Describe(EngineStock engine, int count) =>
        FormattableString.Invariant($"{count} x engine {engine.Id}, size {engine.Size}{(engine.Damaged ? ", damaged" : string.Empty)}");

    // A hold sale of count parts, marked of them salvage-marked.
    private int SalePrice(int catalogue, bool damaged, int count, int marked) =>
        (marked * SellPrice(catalogue, damaged, salvaged: true)) + ((count - marked) * SellPrice(catalogue, damaged));

    // The best fit quartermaster's skill, 0 without one, when the catalogue prices stand (decision 25).
    private int QuartermasterSkill() =>
        _career.Hands.Crew.Where(c => c.Role == CrewRole.Quartermaster && c.IsFit).Select(c => c.Skill).DefaultIfEmpty(0).Max();
}
