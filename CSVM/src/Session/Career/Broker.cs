using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>What a <see cref="BrokerLot"/> holds.</summary>
public enum BrokerGoods
{
    Guns,
    Engine,
    Rockets,
    Plane,
}

/// <summary>One lot the broker trades: <see cref="Count"/> guns of <see cref="Calibre"/>, engines of <see cref="Engine"/>,
/// racks of <see cref="Rocket"/>, or the used plane <see cref="Plane"/>. Only the fields of its <see cref="Goods"/> mean anything.</summary>
public readonly record struct BrokerLot(BrokerGoods Goods, int Count, int Calibre = 0, EngineStock Engine = default, string? Rocket = null, UsedOffer Plane = default)
{
    /// <summary>The ledger's words for the lot.</summary>
    public override string ToString() => Goods switch
    {
        BrokerGoods.Guns => FormattableString.Invariant($"{Count} x .{HangarEconomy.Calibre(Calibre)} gun"),
        BrokerGoods.Engine => FormattableString.Invariant($"{Count} x engine {Engine.Id}, size {Engine.Size}"),
        BrokerGoods.Rockets => FormattableString.Invariant($"{Count} rack(s) of {Rocket}"),
        _ => FormattableString.Invariant($"used airframe {Plane.Airframe}"),
    };
}

/// <summary>A broker's deal: <see cref="Lot"/> at <see cref="Discount"/> percent under the market price. It is open from
/// <see cref="FirstDay"/> to the end of <see cref="LastDay"/>. <see cref="Index"/> is its place in the week's roll.</summary>
public readonly record struct Deal(int Index, BrokerLot Lot, int Discount, int FirstDay, int LastDay)
{
    /// <summary>Whether the deal is open on <paramref name="day"/>.</summary>
    public bool OpenOn(int day) => day >= FirstDay && day <= LastDay;
}

/// <summary>A search request placed with a broker: <see cref="Lot"/>, paid for, reaches the hold on <see cref="Due"/>.</summary>
public readonly record struct SearchRequest(BrokerLot Lot, int Due);

/// <summary>A deal at another port that the radio operator reports, <see cref="Km"/> from <see cref="Voyage.Moored"/>.</summary>
public readonly record struct DealReport(Port Port, int Km, Deal Deal);

/// <summary>Parts a broker seeks this week: <see cref="Lot"/>, bought whole out of the hold, sound or damaged.</summary>
public readonly record struct PartOrder(int Index, BrokerLot Lot);

/// <summary>A tip a broker sells for <see cref="Price"/>: the <see cref="Contract"/> a buyer finds on the port's board.</summary>
public readonly record struct TipOffer(int Index, Contract Contract, int Price);

/// <summary>
/// The brokers, owned by <see cref="CareerState"/> as <c>Broker</c>. One faction stays at each port and a few travel, at most one to
/// a port (<see cref="At"/>), each with its own standing. As far as its standing tier goes, a broker sells tips and deals,
/// buys the parts it seeks and finds buyers for treasure. All of it rolls pure in a seed and the week, so the save keeps only what was
/// settled. Search requests reach the hold some days later, and the radio operator reports the deals at other ports.
/// Every price passes <see cref="Market.BuyPrice"/> or <see cref="Market.SellPrice"/>.
/// </summary>
public sealed class Broker
{
    private const string DealStream = "broker-deals";

    // Draws per deal in the week's roll, so a deal's draws never move another's.
    private const int DrawsPerDeal = 8;

    // What a broker trades is numbered for the week: its deals from 0, then its orders, its tips and its chain. A traveller's stand
    // a hundred above the fixed broker's, so one number names one thing at a port.
    private const int OrderBase = 20;
    private const int TipBase = 30;
    private const int ChainBase = 40;
    private const int NationChain = 60;
    private const int TravellerBase = 100;

    private readonly CareerState _career;
    private readonly HashSet<(string Port, int Index)> _taken = new();
    private readonly List<SearchRequest> _searches = new();
    private readonly List<string[]> _routes = new();

    internal Broker(CareerState career) => _career = career;

    /// <summary>The search requests on their way, the soonest first.</summary>
    public IReadOnlyList<SearchRequest> Searches => _searches;

    /// <summary>The moored port's open deals; none while raiders hold the trip.</summary>
    public IReadOnlyList<Deal> Deals => _career.Voyage.Held != null ? Array.Empty<Deal>() : DealsAt(_career.Voyage.Moored);

    /// <summary>The parts the moored port's brokers seek and have not been sold; none while raiders hold the trip.</summary>
    public IReadOnlyList<PartOrder> Orders => Here(Standing.Neutral).SelectMany(OrdersOf).Where(o => !Settled(o.Index)).ToList();

    /// <summary>The tips the moored port's brokers sell and the gang has not bought; none while raiders hold the trip.</summary>
    public IReadOnlyList<TipOffer> Tips => Here(Standing.Neutral).SelectMany(TipsOf).Where(t => !Settled(t.Index)).ToList();

    /// <summary>The broker in port whose buyers pay the most for treasure; null where none finds any.</summary>
    public Faction? Fence => Here(Standing.Neutral).Where(b => TreasureFactor(b) > 0).MaxBy(TreasureFactor);

    /// <summary>Why no broker trades here, null while one does and the zeppelin is moored.</summary>
    public string? Refusal => _career.Voyage.Held != null ? Lines.Text("career.the_zeppelin_is_under") : Here(Standing.Neutral).Count == 0 ? Lines.Text("career_market.no_broker_in_port") : null;

    /// <summary>How far the radio hears of deals, in km: the radio room's <see cref="MarketTunes.RadioDealReachKm"/> plus
    /// <see cref="MarketTunes.RadioDealReachPerSkillKm"/> per point of the best fit operator's skill; 0 with none aboard.</summary>
    public int RadioReachKm => _career.Hands.RadioOperatorAboard
        ? _career.Zeppelin.AtLevel(Tunes.Market.RadioDealReachKm, ZeppelinModule.RadioRoom) + (Tunes.Market.RadioDealReachPerSkillKm * _career.Hands.RadioOperatorSkill)
        : 0;

    /// <summary>The open deals within <see cref="RadioReachKm"/> of <see cref="Voyage.Moored"/>, the nearest first. Moored it is
    /// every other port's. Under way (<see cref="Voyage.Held"/>) the voyage keeps no position. The reach is then measured from
    /// the port the zeppelin is heading to, which <see cref="Voyage.Moored"/> names, and that port's deals are reported too.</summary>
    public IReadOnlyList<DealReport> Reports
    {
        get
        {
            var from = _career.Voyage.Moored;
            bool underWay = _career.Voyage.Held != null;
            int reach = RadioReachKm;
            return _career.Voyage.Ports.Where(p => underWay || p.Port != from)
                .Select(p => (p.Port, Km: Round(CareerTravel.Km(from, p.Port))))
                .Where(p => p.Km <= reach).OrderBy(p => p.Km)
                .SelectMany(p => DealsAt(p.Port).Select(d => new DealReport(p.Port, p.Km, d))).ToList();
        }
    }

    /// <summary>Every lot a search request can name: one gun of each calibre, one engine of each size and id, one rack
    /// of each rocket. A plane is never searched for.</summary>
    public IEnumerable<BrokerLot> Searchable =>
        Enumerable.Range(0, HangarEconomy.GunTable.Length).Select(c => new BrokerLot(BrokerGoods.Guns, 1, Calibre: c))
            .Concat(from size in Enumerable.Range(0, EngineStock.Sizes)
                    from id in Enumerable.Range(0, HangarEconomy.EngineCostOffsets.Length)
                    select new BrokerLot(BrokerGoods.Engine, 1, Engine: new EngineStock(size, id)))
            .Concat(Rockets(Tunes).Select(id => new BrokerLot(BrokerGoods.Rockets, 1, Rocket: id)));

    private static IReadOnlyList<Faction> Travellers => Factions.Shipped.All.Where(f => f.Kind == FactionKind.Broker && f.Port == null).ToList();

    private CareerTunes Tunes => _career.Tunes;

    /// <summary>The brokers at <paramref name="port"/> this week: its own, then one travelling through.</summary>
    public IReadOnlyList<Faction> At(Port port)
    {
        ArgumentNullException.ThrowIfNull(port);
        var stops = Stops(_career.Week);
        return Factions.Shipped.All.Where(f => f.Kind == FactionKind.Broker && f.Port == port.Id)
            .Concat(Travellers.Where((_, i) => stops[i] == port.Id)).ToList();
    }

    /// <summary>Where a travelling <paramref name="broker"/> is next week, told to a gang it trusts; null for any other.</summary>
    public Port? NextStop(Faction broker) =>
        Travellers.ToList().IndexOf(broker) is >= 0 and var i && TierOf(broker) >= Standing.Trusted ? CareerPorts.Of(Stops(_career.Week + 1)[i]) : null;

    /// <summary>The moored port's broker whose deal, order or tip is numbered <paramref name="index"/>.</summary>
    public Faction? Of(int index) => At(_career.Voyage.Moored).FirstOrDefault(b => Base(b) == index / TravellerBase * TravellerBase);

    /// <summary>The standing tier of <paramref name="broker"/>.</summary>
    public int TierOf(Faction broker) => _career.Standing.TierOf((broker ?? throw new ArgumentNullException(nameof(broker))).Id, Tunes);

    /// <summary>The open deals at <paramref name="port"/>, none bought or not open today. Its own broker deals with a gang it likes, a
    /// traveller with any it does not dislike. One travelling elsewhere is known only to a gang it trusts.</summary>
    public IReadOnlyList<Deal> DealsAt(Port port) => At(port)
        .Where(b => TierOf(b) >= (b.Port != null ? Standing.Neutral + 1 : port == _career.Voyage.Moored ? Standing.Neutral : Standing.Trusted))
        .SelectMany(b => Roll(SeedOf(b), _career.Week, Tunes).Select(d => d with
        {
            Index = Base(b) + d.Index,
            Discount = d.Discount + (b.Port == null && TierOf(b) > Standing.Neutral ? Tunes.Market.TravellerDealDiscount : 0),
        }))
        .Where(d => d.OpenOn(_career.Day) && !_taken.Contains((port.Id, d.Index))).ToList();

    /// <summary>The moored port's open deal of roll index <paramref name="index"/>, null when none is open.</summary>
    public Deal? OpenDeal(int index) => Deals.Where(d => d.Index == index).Select(d => (Deal?)d).FirstOrDefault();

    /// <summary>What <paramref name="lot"/> costs at the moored port's market: guns, engines and racks at
    /// <see cref="Market.BuyPrice"/>, a used plane of stock loadout <paramref name="fit"/> at <see cref="Market.UsedPlaneBuyPrice"/>.</summary>
    public int MarketPrice(BrokerLot lot, LoadoutDef? fit = null)
    {
        var market = _career.Market;
        return lot.Goods switch
        {
            BrokerGoods.Guns => lot.Count * market.BuyPrice(new GunStock(lot.Calibre).CataloguePrice),
            BrokerGoods.Engine => lot.Count * market.BuyPrice(lot.Engine.CataloguePrice),
            BrokerGoods.Rockets => lot.Count * market.RackBuyPrice(lot.Rocket!),
            _ => market.UsedPlaneBuyPrice(lot.Plane.Plane(fit), fit),
        };
    }

    /// <summary>What <paramref name="deal"/> costs: its <see cref="MarketPrice"/> less its discount.</summary>
    public int DealPrice(Deal deal, LoadoutDef? fit = null) =>
        Round(MarketPrice(deal.Lot, fit) * (100 - deal.Discount) / 100.0);

    /// <summary>What a search request for <paramref name="lot"/> costs: its <see cref="MarketPrice"/> with
    /// <see cref="MarketTunes.BrokerSearchMarkup"/> on it.</summary>
    public int SearchPrice(BrokerLot lot) =>
        Round(MarketPrice(lot) * (1 + Tunes.Market.BrokerSearchMarkup));

    /// <summary>Buys the moored port's deal of roll index <paramref name="index"/> into the hold, or a plane into the gang's
    /// planes named <paramref name="type"/> and the lowest free number. Refused, changing nothing, under <see cref="Refusal"/>,
    /// for a deal not open, with the hangar deck full for a plane, or short of cash.</summary>
    public bool BuyDeal(int index, string type, LoadoutDef? fit = null)
    {
        if (Refusal != null || OpenDeal(index) is not { } deal)
        {
            return false;
        }

        var lot = deal.Lot;
        PlaneInstance? plane = null;
        if (lot.Goods == BrokerGoods.Plane)
        {
            plane = lot.Plane.Plane(fit);
            plane.Build.Name = _career.FreeName(type);
        }

        if ((plane != null && _career.HangarFull) || !_career.Pay(LedgerCategory.Market, DealPrice(deal, fit), "broker's deal: " + (plane?.Build.Name ?? lot.ToString())))
        {
            return false;
        }

        _taken.Add((_career.Voyage.Moored.Id, index));
        if (plane != null)
        {
            _career.AddPlane(plane);
        }
        else
        {
            Stow(lot);
        }

        return true;
    }

    /// <summary>What <paramref name="broker"/>'s buyers pay of <see cref="MarketTunes.TreasureOffer"/>.</summary>
    public double TreasureFactor(Faction broker) =>
        Tunes.Market.BrokerTreasureFactors[TierOf(broker)] * (broker.Port == null ? Tunes.Market.TravellerTreasureFactor : 1);

    /// <summary>How many of <paramref name="order"/>'s parts the hold has, damaged ones too.</summary>
    public int HeldFor(PartOrder order) => order.Lot.Goods == BrokerGoods.Guns
        ? _career.Hold.GunsOf(new GunStock(order.Lot.Calibre)) + _career.Hold.GunsOf(new GunStock(order.Lot.Calibre, true))
        : _career.Hold.EnginesOf(order.Lot.Engine) + _career.Hold.EnginesOf(order.Lot.Engine.As(true));

    /// <summary>What <paramref name="order"/> pays at <see cref="MarketTunes.BrokerOrderRate"/>, the hold's damaged parts going first.</summary>
    public int OrderPrice(PartOrder order)
    {
        int damaged = DamagedFor(order);
        int catalogue = order.Lot.Goods == BrokerGoods.Guns ? new GunStock(order.Lot.Calibre).CataloguePrice : order.Lot.Engine.CataloguePrice;
        return (damaged * _career.Market.SellPrice(catalogue, true, Tunes.Market.BrokerOrderRate))
            + ((order.Lot.Count - damaged) * _career.Market.SellPrice(catalogue, false, Tunes.Market.BrokerOrderRate));
    }

    /// <summary>Sells the parts of order <paramref name="index"/> out of the hold at <see cref="OrderPrice"/>, which raises the broker's
    /// standing. Refused, changing nothing, for an order not open or with too few aboard.</summary>
    public bool FillOrder(int index)
    {
        if (Orders.Where(o => o.Index == index).Select(o => (PartOrder?)o).FirstOrDefault() is not { } order || HeldFor(order) < order.Lot.Count)
        {
            return false;
        }

        int price = OrderPrice(order);
        int damaged = DamagedFor(order);
        int sound = order.Lot.Count - damaged;
        if (order.Lot.Goods == BrokerGoods.Guns)
        {
            _career.Hold.TakeGuns(new GunStock(order.Lot.Calibre, true), damaged);
            _career.Hold.TakeGuns(new GunStock(order.Lot.Calibre), sound);
        }
        else
        {
            _career.Hold.TakeEngines(order.Lot.Engine.As(true), damaged);
            _career.Hold.TakeEngines(order.Lot.Engine, sound);
        }

        _taken.Add((_career.Voyage.Moored.Id, index));
        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, price, "broker's order: " + order.Lot);
        _career.Standing.Change(Of(index)?.Id, Tunes.BrokerTrust);
        return true;
    }

    /// <summary>Buys tip <paramref name="index"/>, which then stands on the moored port's board until it expires. Refused, changing
    /// nothing, for a tip not on sale or short of cash.</summary>
    public bool BuyTip(int index)
    {
        if (Tips.Where(t => t.Index == index).Select(t => (TipOffer?)t).FirstOrDefault() is not { } tip
            || !_career.Pay(LedgerCategory.Market, tip.Price, "broker's tip: " + tip.Contract.Job))
        {
            return false;
        }

        _taken.Add((_career.Voyage.Moored.Id, index));
        _career.Voyage.Board.Post(tip.Contract);
        return true;
    }

    /// <summary>Places a search request for <paramref name="lot"/> at <see cref="SearchPrice"/>, due
    /// <see cref="MarketTunes.BrokerSearchDays"/> from today. Refused, changing nothing, under <see cref="Refusal"/>, for a
    /// plane, a lot not of one, an unpriced rocket, or short of cash. Every <see cref="Searchable"/> lot is of one.</summary>
    public bool Search(BrokerLot lot)
    {
        if (Refusal != null || lot.Goods == BrokerGoods.Plane || lot.Count != 1
            || (lot.Goods == BrokerGoods.Rockets && !Rockets(Tunes).Contains(lot.Rocket!))
            || !_career.Pay(LedgerCategory.Market, SearchPrice(lot), "broker's search: " + lot))
        {
            return false;
        }

        _searches.Add(new SearchRequest(lot, _career.Day + Tunes.Market.BrokerSearchDays));
        return true;
    }

    /// <summary>The deals a broker at the port of <paramref name="portSeed"/> offers in <paramref name="week"/>, on a stream of
    /// their own so no other draw moves. Each is guns, an engine or racks, or at <see cref="MarketTunes.BrokerDealPlaneChance"/>
    /// a used plane, whatever the port's shelf carries. Pure in the seed and the week.</summary>
    internal static IReadOnlyList<Deal> Roll(ulong portSeed, int week, CareerTunes tunes)
    {
        var dice = CareerDice.For(portSeed, DealStream, week);
        var deals = new List<Deal>();
        var rockets = Rockets(tunes);
        for (int i = 0, n = dice.Range(0, tunes.Market.BrokerDeals.Min, tunes.Market.BrokerDeals.Max); i < n; i++)
        {
            int draw = 1 + (i * DrawsPerDeal);
            BrokerLot lot = dice.Unit(draw) < tunes.Market.BrokerDealPlaneChance
                ? new BrokerLot(BrokerGoods.Plane, 1, Plane: new UsedOffer(dice.Range(draw + 2, 0, HangarEconomy.Airframes.Length - 1), dice.Next(draw + 3)))
                : dice.Range(draw + 1, 0, rockets.Count > 0 ? 2 : 1) switch
                {
                    0 => new BrokerLot(BrokerGoods.Guns, dice.Range(draw + 2, 1, tunes.Market.MaxMarketGuns), Calibre: dice.Range(draw + 3, 0, HangarEconomy.GunTable.Length - 1)),
                    1 => new BrokerLot(BrokerGoods.Engine, 1, Engine: new EngineStock(dice.Range(draw + 2, 0, EngineStock.Sizes - 1), dice.Range(draw + 3, 0, HangarEconomy.EngineCostOffsets.Length - 1))),
                    _ => new BrokerLot(BrokerGoods.Rockets, dice.Range(draw + 2, 1, Math.Max(1, tunes.Market.MaxRocketRacks)), Rocket: rockets[dice.Range(draw + 3, 0, rockets.Count - 1)]),
                };
            // Each deal opens on its own day of the week, so a port with a broker offers something on most days.
            int days = Math.Min(CareerTunes.DaysPerWeek, dice.Range(draw + 5, tunes.Market.BrokerDealDays.Min, tunes.Market.BrokerDealDays.Max));
            int first = (week * CareerTunes.DaysPerWeek) + dice.Range(draw + 6, 0, CareerTunes.DaysPerWeek - days);
            deals.Add(new Deal(i, lot, dice.Range(draw + 4, tunes.Market.BrokerDealDiscount.Min, tunes.Market.BrokerDealDiscount.Max), first, first + days - 1));
        }

        return deals;
    }

    /// <summary>The roll indices bought at <paramref name="port"/> this week; the store's seam.</summary>
    internal IEnumerable<int> TakenAt(Port port) => _taken.Where(t => t.Port == port.Id).Select(t => t.Index).Order();

    /// <summary>Marks deal <paramref name="index"/> at <paramref name="port"/> bought; the store's seam.</summary>
    internal void RestoreTaken(Port port, int index) => _taken.Add((port.Id, index));

    /// <summary>Puts back a saved search request; the store's seam.</summary>
    internal void RestoreSearch(SearchRequest request) => _searches.Add(request);

    /// <summary>The payday's new week: last week's deals are gone, so what was bought of them is forgotten.</summary>
    internal void NewWeek() => _taken.Clear();

    /// <summary>Stows every search request due by today in the hold: the hub's day loop, in port or under way.</summary>
    internal void Deliver()
    {
        foreach (var due in _searches.Where(s => s.Due <= _career.Day).ToList())
        {
            Stow(due.Lot);
            _searches.Remove(due);
        }
    }

    /// <summary>Posts the first job of a new chain from each broker in port that likes the gang. The port's nation posts one if it honours
    /// the gang. Each starts at most one a week, at <see cref="MarketTunes.BrokerChainChance"/>. A faction whose last chain is still open on the board or in the air starts none.</summary>
    internal void PostJobs()
    {
        var port = _career.Voyage.Moored;
        var nation = _career.Voyage.Held == null && Factions.Shipped.Of(port.Nation) is { } owner && TierOf(owner) == Standing.Honoured ? owner : null;
        foreach (var broker in Here(Standing.Neutral + 1).Concat(nation == null ? Array.Empty<Faction>() : new[] { nation }))
        {
            int index = broker == nation ? NationChain : Base(broker) + ChainBase;
            int steps = broker == nation ? Tunes.Market.NationChainSteps : Tunes.Market.BrokerChainSteps[TierOf(broker)];
            bool Open(Contract? c) => c is { ChainSteps: > 0 } && c.Broker == broker.Id;
            if (steps == 0 || Settled(index) || Open(_career.Jobs.ActiveContract) || _career.Voyage.Board.Offers.Any(Open)
                || CareerDice.For(SeedOf(broker), "broker-chain", _career.Week).Unit(0) >= Tunes.Market.BrokerChainChance)
            {
                continue;
            }

            _taken.Add((port.Id, index));
            Post(port, ContractBoard.BrokerIdBase - (_career.Week * 1000) - index, _career.Day, broker.Id, 1, steps, null);
        }
    }

    /// <summary>Posts the step after a met <paramref name="contract"/> of a chain, against the same target, to the moored board as of
    /// <paramref name="day"/>. Returns it; null for the last step and for any other contract.</summary>
    internal Contract? Continue(Contract contract, int day) => contract.ChainStep < contract.ChainSteps
        ? Post(_career.Voyage.Moored, contract.Id - 1, day, contract.Broker!, contract.ChainStep + 1, contract.ChainSteps, contract.TargetFaction)
        : null;

    // The rocket ids in one order, the deals' and the searches' alike.
    private static List<string> Rockets(CareerTunes tunes) => tunes.Market.RocketPrices.Keys.Order(StringComparer.Ordinal).ToList();

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    private static int Base(Faction broker) => broker.Port != null ? 0 : TravellerBase;

    // The moored port's brokers of at least that tier; none while raiders hold the trip.
    private IReadOnlyList<Faction> Here(int tier) =>
        _career.Voyage.Held != null ? Array.Empty<Faction>() : At(_career.Voyage.Moored).Where(b => TierOf(b) >= tier).ToList();

    private bool Settled(int index) => _taken.Contains((_career.Voyage.Moored.Id, index));

    private int DamagedFor(PartOrder order) => Math.Min(order.Lot.Count, order.Lot.Goods == BrokerGoods.Guns
        ? _career.Hold.GunsOf(new GunStock(order.Lot.Calibre, true))
        : _career.Hold.EnginesOf(order.Lot.Engine.As(true)));

    // A fixed broker rolls on its port's seed, a traveller on one of its own.
    private ulong SeedOf(Faction broker) => broker.Port is { } port ? _career.Voyage.PortAt(port)!.Seed : CareerDice.For(_career.Seed, "broker " + broker.Id).Next(0);

    private Contract? Post(Port port, int id, int day, string broker, int step, int steps, string? target)
    {
        var offer = ContractBoard.BrokerStep(port, _career.Voyage.PortAt(port.Id)!.Seed, id, day, broker, step, steps, target, Tunes, _career.Standing, _career.Rivals);
        if (offer != null)
        {
            _career.Voyage.Board.Post(offer);
        }

        return offer;
    }

    // Guns of one calibre and one engine a week.
    private IEnumerable<PartOrder> OrdersOf(Faction broker)
    {
        var dice = CareerDice.For(SeedOf(broker), "broker-orders", _career.Week);
        yield return new PartOrder(Base(broker) + OrderBase, new BrokerLot(BrokerGoods.Guns, dice.Range(0, Tunes.Market.BrokerOrderGuns.Min, Tunes.Market.BrokerOrderGuns.Max),
            Calibre: dice.Range(1, 0, HangarEconomy.GunTable.Length - 1)));
        yield return new PartOrder(Base(broker) + OrderBase + 1, new BrokerLot(BrokerGoods.Engine, 1,
            Engine: new EngineStock(dice.Range(2, 0, EngineStock.Sizes - 1), dice.Range(3, 0, HangarEconomy.EngineCostOffsets.Length - 1))));
    }

    private IEnumerable<TipOffer> TipsOf(Faction broker)
    {
        var port = _career.Voyage.Moored;
        double factor = (broker.Port != null ? Tunes.Market.BrokerTipFactors : Tunes.Market.TravellerTipFactors)[TierOf(broker)];
        for (int i = 0; factor > 0 && i < (broker.Port != null ? Tunes.Market.BrokerTips.Fixed : Tunes.Market.BrokerTips.Travelling); i++)
        {
            int index = Base(broker) + TipBase + i;
            if (ContractBoard.BrokerTip(port, _career.Voyage.PortAt(port.Id)!.Seed, ContractBoard.BrokerIdBase - (_career.Week * 1000) - index, _career.Day, factor,
                Tunes, _career.Standing, _career.Rivals) is { } tip)
            {
                yield return new TipOffer(index, tip with { Broker = broker.Id }, Round(tip.HaulValue * Tunes.Market.BrokerTipPrice / 10) * 10);
            }
        }
    }

    // Each traveller's port in that week, walked from the first. One moves on at CareerTunes.BrokerMoveChance, never to a port
    // another traveller holds this week or the next, so no two meet.
    private string[] Stops(int week)
    {
        for (int w = _routes.Count; w <= week; w++)
        {
            var was = w == 0 ? null : _routes[w - 1];
            var now = new string[Travellers.Count];
            for (int i = 0; i < now.Length; i++)
            {
                var dice = CareerDice.For(_career.Seed, "broker-route", w, i);
                var free = CareerPorts.All.Select(p => p.Id).Where(p => was?.Contains(p) != true && !now.Contains(p)).ToList();
                now[i] = was != null && (free.Count == 0 || dice.Unit(0) >= Tunes.Market.BrokerMoveChance) ? was[i] : free[dice.Range(1, 0, free.Count - 1)];
            }

            _routes.Add(now);
        }

        return _routes[week];
    }

    // A lot into the hold: guns by the barrel, engines whole, racks as their rockets.
    private void Stow(BrokerLot lot)
    {
        var hold = _career.Hold;
        switch (lot.Goods)
        {
            case BrokerGoods.Guns:
                hold.AddGuns(new GunStock(lot.Calibre), lot.Count);
                break;
            case BrokerGoods.Engine:
                hold.AddEngines(lot.Engine.As(false), lot.Count);
                break;
            case BrokerGoods.Rockets:
                hold.AddRockets(lot.Rocket!, lot.Count * Tunes.Market.RocketRack(lot.Rocket!));
                break;
        }
    }
}
