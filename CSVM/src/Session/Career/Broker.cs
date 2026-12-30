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

/// <summary>
/// The broker as a dealer, owned by <see cref="CareerState"/> as <c>Broker</c>. A port with a broker this week
/// (<see cref="Market.BrokerAt"/>) offers deals, a few lots under the market price for a few days. They roll pure in the
/// port's seed and the week, so the save keeps only the ones bought. The broker in port takes search requests, paid at
/// a markup and stowed in the hold some days later wherever the zeppelin is. The radio operator reports the deals at
/// other ports within the radio's reach. Every price passes <see cref="Market.BuyPrice"/>.
/// </summary>
public sealed class Broker
{
    private const string DealStream = "broker-deals";

    // Draws per deal in the week's roll, so a deal's draws never move another's.
    private const int DrawsPerDeal = 8;

    private readonly CareerState _career;
    private readonly HashSet<(string Port, int Index)> _taken = new();
    private readonly List<SearchRequest> _searches = new();

    internal Broker(CareerState career) => _career = career;

    /// <summary>The search requests on their way, the soonest first.</summary>
    public IReadOnlyList<SearchRequest> Searches => _searches;

    /// <summary>The moored port's open deals; none while raiders hold the trip.</summary>
    public IReadOnlyList<Deal> Deals => _career.Voyage.Held != null ? Array.Empty<Deal>() : DealsAt(_career.Voyage.Moored);

    /// <summary>Why the broker trades nothing here, null while one is in port and the zeppelin moored.</summary>
    public string? Refusal => _career.Voyage.Held != null ? Lines.Text("career.the_zeppelin_is_under") : !_career.Market.BrokerInPort ? Lines.Text("career_market.no_broker_in_port") : null;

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

    private CareerTunes Tunes => _career.Tunes;

    /// <summary>The open deals at <paramref name="port"/>: none without a broker there this week, and none bought or not open today.</summary>
    public IReadOnlyList<Deal> DealsAt(Port port) =>
        !_career.Market.BrokerAt(port) ? Array.Empty<Deal>()
            : Roll(_career.Voyage.PortAt(port.Id)!.Seed, _career.Week, Tunes).Where(d => d.OpenOn(_career.Day) && !_taken.Contains((port.Id, d.Index))).ToList();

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

    // The rocket ids in one order, the deals' and the searches' alike.
    private static List<string> Rockets(CareerTunes tunes) => tunes.Market.RocketPrices.Keys.Order(StringComparer.Ordinal).ToList();

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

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
