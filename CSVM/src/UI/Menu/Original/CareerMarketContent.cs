using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>A filter of the Market tab's table: everything, or one kind of goods.</summary>
internal enum MarketFilter
{
    Everything,
    Ammunition,
    Parts,
    Cargo,
    Broker,
}

/// <summary>
/// One line of the Market tab's table: one stock, on the shelf, in the hold or both (PLAN-career-logbook C39). Just one
/// of <see cref="Rounds"/>, <see cref="Rocket"/>, <see cref="Gun"/>, <see cref="Engine"/> and <see cref="Crate"/> is set.
/// The counts, <see cref="Held"/> and <see cref="Shelf"/>, are of rounds, rockets, parts or crates. The package's count,
/// <see cref="Per"/>, is 1 for a part or a crate.
/// </summary>
internal sealed record MarketItem(string Key, MarketFilter Kind, string Name, int Held, int Shelf, int Per)
{
    public AmmoLine? Rounds { get; init; }

    public string? Rocket { get; init; }

    public GunStock? Gun { get; init; }

    public EngineStock? Engine { get; init; }

    public GoodsKind? Crate { get; init; }

    /// <summary>A broker's deal in port, bought whole at <see cref="Cost"/>.</summary>
    public Deal? Deal { get; init; }

    /// <summary>A broker's tip in port, bought at <see cref="Cost"/>.</summary>
    public TipOffer? Tip { get; init; }

    /// <summary>Parts a broker in port seeks, sold whole out of the hold.</summary>
    public PartOrder? Wanted { get; init; }

    /// <summary>A lot the broker in port searches for at <see cref="Cost"/>.</summary>
    public BrokerLot? Search { get; init; }

    /// <summary>A search request on its way; nothing to buy.</summary>
    public SearchRequest? Ordered { get; init; }

    /// <summary>A deal the radio reports at another port; nothing to buy here.</summary>
    public DealReport? Report { get; init; }

    /// <summary>A broker line's price, worked out as the table is built.</summary>
    public int? Cost { get; init; }

    /// <summary>Whole packages on the shelf.</summary>
    public int ShelfPackages => Shelf / Per;
}

/// <summary>
/// What the logbook's Market tab trades and says, pure over the career's state. The table, <see cref="Items"/>, holds
/// every stock on the shelf and in the hold. The rest are its prices and refusals, the buys and sales a press makes, and the
/// picked item's flavour text, figures and fits. Prices and quantities are <see cref="Market"/>'s; the spread,
/// <see cref="CareerMarketSpread"/>, lays it out.
/// </summary>
internal static class CareerMarketContent
{
    /// <summary>A shift-click's count.</summary>
    public const int Ten = 10;

    // The original's description bodies: IDS_AMMODESCRIPTION by ammunition index, IDS_ROCKETDESCRIPTION by rocket-table
    // row (docs/formats/campaign-screens.md).
    private const int AmmoProseString = 3370;
    private const int RocketProseString = 3410;

    private static readonly AmmoKind[] Kinds = { AmmoKind.Slug, AmmoKind.DumDum, AmmoKind.ArmourPiercing, AmmoKind.Magnesium };

    /// <summary>The filter tabs' words, in <see cref="MarketFilter"/> order.</summary>
    public static IReadOnlyList<string> FilterWords => new[] { Lines.Text("career_market.all"), Lines.Text("career_market.ammo"), Lines.Text("career.parts"), Lines.Text("career_market.cargo"), Lines.Text("career_market.broker") };

    /// <summary>The table under <paramref name="filter"/>: rounds, rockets, guns, engines, then the port's goods and the hold's crates. The rounds
    /// are the shelf's in the calibres the gang mounts and every one the hold has, slug never. A stock both on the shelf and
    /// in the hold is one line.</summary>
    public static List<MarketItem> Items(CareerFeature career, CareerState state, MarketFilter filter)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        var shelf = state.Voyage.Shelf;
        var hold = state.Hold;
        var items = new List<MarketItem>();
        if (filter is MarketFilter.Everything or MarketFilter.Ammunition)
        {
            var mounted = state.Planes.SelectMany(p => p.Build.Guns).Select(g => g.Calibre).OfType<int>().ToHashSet();
            var lines = shelf.SpecialistStock.Where(p => shelf.PackagesOf(p.Key) > 0 && mounted.Contains(p.Key.Calibre)).Select(p => p.Key)
                .Concat(hold.Rounds.Where(p => p.Key.Kind != AmmoKind.Slug).Select(p => p.Key))
                .Distinct().OrderBy(l => l.Calibre).ThenBy(l => l.Kind);
            items.AddRange(lines.Select(l => new MarketItem(
                "r:" + l.Calibre.ToString(CultureInfo.InvariantCulture) + ":" + l.Kind, MarketFilter.Ammunition, RoundsName(career, l),
                hold.RoundsOf(l), shelf.PackagesOf(l) * PortShelf.RoundsPerPackage(l.Calibre), PortShelf.RoundsPerPackage(l.Calibre))
            { Rounds = l }));
            var rockets = shelf.RocketStock.Where(p => shelf.RacksOf(p.Key, state.Tunes) > 0).Select(p => p.Key)
                .Concat(hold.Rockets.Select(p => p.Key)).Distinct().Order(StringComparer.Ordinal);
            items.AddRange(rockets.Select(id => new MarketItem(
                "k:" + id, MarketFilter.Ammunition, career.RocketLabel(id),
                hold.RocketsOf(id), shelf.RacksOf(id, state.Tunes) * state.Tunes.Market.RocketRack(id), state.Tunes.Market.RocketRack(id))
            { Rocket = id }));
        }

        if (filter is MarketFilter.Everything or MarketFilter.Parts)
        {
            var guns = shelf.Guns.Select(p => new GunStock(p.Key)).Concat(hold.Guns.Select(p => p.Key)).Distinct()
                .OrderBy(g => g.Calibre).ThenBy(g => g.Damaged);
            items.AddRange(guns.Select(g => new MarketItem(
                "g:" + g.Calibre.ToString(CultureInfo.InvariantCulture) + (g.Damaged ? ":d" : string.Empty), MarketFilter.Parts, GunName(g),
                hold.GunsOf(g), g.Damaged ? 0 : shelf.GunsOf(g.Calibre), 1)
            { Gun = g }));
            var engines = shelf.Engines.Select(p => p.Key).Concat(hold.Engines.Select(p => p.Key)).Distinct()
                .OrderBy(e => e.Size).ThenBy(e => e.Id).ThenBy(e => e.Damaged);
            items.AddRange(engines.Select(e => new MarketItem(
                "e:" + EngineKey(e) + (e.Damaged ? ":d" : string.Empty), MarketFilter.Parts, EngineName(e),
                hold.EnginesOf(e), e.Damaged ? 0 : shelf.EnginesOf(e), 1)
            { Engine = e }));
        }

        if (filter is MarketFilter.Everything or MarketFilter.Cargo)
        {
            var crates = shelf.Goods.Where(g => g.Value > 0).Select(g => g.Key).Concat(state.Spoils.Crates.Where(c => c.Value > 0).Select(c => c.Key)).Distinct().Order();
            items.AddRange(crates.Select(k => new MarketItem(
                "c:" + k, MarketFilter.Cargo, Words(k), state.Spoils.Crates.GetValueOrDefault(k), shelf.CratesOf(k), 1)
            { Crate = k }));
        }

        if (filter == MarketFilter.Broker)
        {
            items.AddRange(BrokerItems(career, state));
        }

        return items;
    }

    /// <summary>The Broker filter's lines: the tips, the parts sought, the deals in port and the lots it searches for. Then the requests on their way and
    /// the radio's reports of deals at other ports.</summary>
    public static IEnumerable<MarketItem> BrokerItems(CareerFeature career, CareerState state)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        var broker = state.Broker;
        foreach (var tip in broker.Tips)
        {
            yield return new MarketItem("bt:" + Digits(tip.Index), MarketFilter.Broker, Lines.Format("career_market.tip", CareerBriefing.Title(tip.Contract.Job)), 0, 1, 1)
            { Tip = tip, Cost = tip.Price };
        }

        foreach (var order in broker.Orders)
        {
            int count = order.Lot.Count;
            yield return new MarketItem("bw:" + Digits(order.Index), MarketFilter.Broker, Lines.Format("career_market.wanted", LotName(career, order.Lot)),
                broker.HeldFor(order) >= count ? count : 0, 0, count)
            { Wanted = order };
        }

        foreach (var deal in broker.Deals)
        {
            yield return new MarketItem("bd:" + Digits(deal.Index), MarketFilter.Broker, Lines.Format("career_market.deal", DealName(career, deal)), 0, 1, 1)
            { Deal = deal, Cost = broker.DealPrice(deal, career.StockFit(deal.Lot.Plane.Airframe)) };
        }

        if (broker.Refusal == null)
        {
            foreach (var lot in broker.Searchable)
            {
                yield return new MarketItem("bs:" + lot, MarketFilter.Broker, Lines.Format("career_market.search", LotName(career, lot)), 0, 1, 1)
                { Search = lot, Cost = broker.SearchPrice(lot) };
            }
        }

        for (int i = 0; i < broker.Searches.Count; i++)
        {
            yield return new MarketItem("bo:" + Digits(i), MarketFilter.Broker, Lines.Format("career_market.ordered", LotName(career, broker.Searches[i].Lot)), 0, 0, 1)
            { Ordered = broker.Searches[i] };
        }

        foreach (var report in broker.Reports)
        {
            yield return new MarketItem("br:" + report.Port.Id + ":" + Digits(report.Deal.Index), MarketFilter.Broker,
                report.Port.Name + ": " + DealName(career, report.Deal), 0, 0, 1)
            { Report = report };
        }
    }

    /// <summary>A broker line's facts on the right page; null for any other line.</summary>
    public static IEnumerable<string>? BrokerFacts(CareerFeature career, CareerState state, MarketItem item)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(item);
        var broker = state.Broker;
        return item switch
        {
            { Tip: { } tip } => Who(state, tip.Index).Concat(new[]
            {
                Lines.Format("career_market.tip_target", Factions.NameOf(tip.Contract.TargetFaction ?? string.Empty)),
                Lines.Format("career_market.tip_threat", Digits(tip.Contract.Threat)),
                Lines.Format("career_market.tip_haul", tip.Contract.Treasure?.Name ?? Money(tip.Contract.Haul)),
                Lines.Format("career_market.open_to_day", Digits(tip.Contract.ExpiresOn)),
            }),
            { Wanted: { } order } => Who(state, order.Index).Concat(new[]
            {
                Lines.Format("career_market.in_the_hold_of", Digits(broker.HeldFor(order)), Digits(order.Lot.Count)),
                Lines.Format("career_market.pays", Money(broker.OrderPrice(order))),
            }),
            { Deal: { } deal } => Who(state, deal.Index).Concat(new[]
            {
                Lines.Format("career_market.market_price", Money(broker.MarketPrice(deal.Lot, career.StockFit(deal.Lot.Plane.Airframe)))),
                Lines.Format("career_market.deal_price", Money(item.Cost ?? 0)),
                Lines.Format("career_market.open_to_day", Digits(deal.LastDay)),
            }),
            { Search: { } lot } => new[] { Lines.Format("career_market.market_price", Money(broker.MarketPrice(lot))), Lines.Format("career_market.search_price", Money(item.Cost ?? 0)), Lines.Format("career_market.arrives_in", Days(state.Tunes.Market.BrokerSearchDays)) },
            { Ordered: { } ordered } => new[] { Lines.Format("career_market.arrives_on_day", Digits(ordered.Due)) },
            { Report: { } report } => new[]
            {
                Lines.Format("career_market.place_distance", report.Port.Name, Digits(report.Km)),
                Lines.Format("career_market.off_open_to_day", Digits(report.Deal.Discount), Digits(report.Deal.LastDay)),
                Lines.Format("career_market.radio_reach_km", Digits(broker.RadioReachKm)),
            },
            _ => null,
        };
    }

    /// <summary>What one package, part or crate of <paramref name="item"/> costs; null for what the shelf never sells
    /// (a damaged part).</summary>
    public static int? BuyPrice(CareerState state, MarketItem item)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(item);
        var market = state.Market;
        return item switch
        {
            { Cost: { } cost } => cost,
            { Rounds: { } line } => market.PackageBuyPrice(line),
            { Rocket: { } id } => market.RackBuyPrice(id),
            { Gun: { Damaged: false } gun } => market.BuyPrice(gun.CataloguePrice),
            { Engine: { Damaged: false } engine } => market.BuyPrice(engine.CataloguePrice),
            { Crate: { } kind } => market.CargoBuyPrice(kind),
            _ => null,
        };
    }

    /// <summary>What the port pays for the next sale of <paramref name="item"/>: one package, or the part the hold has left,
    /// one part or one crate. With none held, a whole package's.</summary>
    public static int SalePrice(CareerState state, MarketItem item)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(item);
        var market = state.Market;
        int next = item.Held > 0 ? Math.Min(item.Held, item.Per) : item.Per;
        return item switch
        {
            { Wanted: { } order } => state.Broker.OrderPrice(order),
            { Rounds: { } line } => market.RoundsSalePrice(line, next),
            { Rocket: { } id } => market.RocketsSalePrice(id, next),
            { Gun: { } gun } => market.SellPrice(gun.CataloguePrice, gun.Damaged),
            { Engine: { } engine } => market.SellPrice(engine.CataloguePrice, engine.Damaged),
            { Crate: { } kind } => market.CargoPrice(kind),
            _ => 0,
        };
    }

    /// <summary>The table's price cell: a package's buy price where the shelf has some, else the next sale's.</summary>
    public static int Price(CareerState state, MarketItem item) =>
        item.ShelfPackages > 0 && BuyPrice(state, item) is { } price ? price : SalePrice(state, item);

    /// <summary>How many packages BUY takes, up to <paramref name="want"/>: what the shelf has, the cash covers and, for a
    /// crate, the cargo hold has room for.</summary>
    public static int BuyCount(CareerState state, MarketItem item, int want) =>
        BuyPrice(state, item) is { } price && !HangarFullFor(state, item)
            ? Math.Min(Math.Min(Math.Max(0, want), state.Market.Affordable(price, item.ShelfPackages)), item.Crate != null ? state.Market.CargoRoom : int.MaxValue)
            : 0;

    /// <summary>Why BUY is refused while the shelf has some: a full cargo hold for a crate, else the cash; null otherwise.</summary>
    public static string? BuyRefusal(CareerState state, MarketItem item) =>
        item.ShelfPackages > 0 && BuyPrice(state, item) is { } price
            ? item.Crate != null && state.Market.CargoRoom == 0 ? Lines.Text("career_market.the_cargo_hold_is")
                : HangarFullFor(state, item) ? Lines.Text("career.the_hangar_deck_is") : Short(state, price)
            : null;

    /// <summary>Buys up to <paramref name="want"/> packages, parts or crates of <paramref name="item"/> as far as the shelf
    /// and the cash go (<see cref="BuyCount"/>); false when not one.</summary>
    public static bool Buy(CareerFeature career, CareerState state, MarketItem item, int want)
    {
        ArgumentNullException.ThrowIfNull(career);
        int n = BuyCount(state, item, want);
        return n > 0 && item switch
        {
            { Rounds: { } line } => career.BuyRounds(line, n),
            { Rocket: { } id } => career.BuyRockets(id, n),
            { Gun: { } gun } => career.BuyGuns(gun.Calibre, n),
            { Engine: { } engine } => career.BuyEngine(engine, n),
            { Crate: { } kind } => career.BuyCargo(kind, n),
            { Tip: { } tip } => career.BuyTip(tip.Index),
            { Deal: { } deal } => career.BuyDeal(deal.Index),
            { Search: { } lot } => career.Search(lot),
            _ => false,
        };
    }

    /// <summary>Sells up to <paramref name="want"/> packages, parts or crates of <paramref name="item"/>, the last package the
    /// part the hold has left; <see cref="int.MaxValue"/> sells it all. False with none held.</summary>
    public static bool Sell(CareerFeature career, MarketItem item, int want)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(item);
        int n = Math.Min(Math.Max(0, want), item.Held);
        return item.Held > 0 && want > 0 && item switch
        {
            { Wanted: { } order } => career.FillOrder(order.Index),
            { Rounds: { } line } => career.SellRounds(line, want),
            { Rocket: { } id } => career.SellRockets(id, want),
            { Gun: { } gun } => career.SellGuns(gun, n),
            { Engine: { } engine } => career.SellEngine(engine, n),
            { Crate: { } kind } => career.SellCargo(kind, n),
            _ => false,
        };
    }

    /// <summary>A line's four cells: held, name, shelf and price, the counts in packages ("1.4"), a nought as "-".</summary>
    public static string[] Cells(CareerState state, MarketItem item) =>
        new[]
        {
            Count(item.Held, item.Per), item.Name, Count(item.ShelfPackages, 1),
            item.Ordered is { } ordered ? Lines.Format("career_market.day_of", Digits(ordered.Due)) : item.Report is { } report ? Lines.Format("career_market.distance", Digits(report.Km)) : Money(Price(state, item)),
        };

    /// <summary>The flavour text: the data file's entry for the item, else the original game's prose (ammunition, rockets,
    /// guns), else none.</summary>
    public static string Prose(CareerFeature career, MarketItem item, UiStrings strings, CareerMarketTexts texts)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(texts);
        if (texts.For(TextKey(item)) is { } own)
        {
            return own;
        }

        return item switch
        {
            { Rounds: { } line } => strings.Text(AmmoProseString + Array.IndexOf(Kinds, line.Kind)),
            { Rocket: { } id } when career.RocketRow(id) is >= 0 and var row => strings.Text(RocketProseString + row),
            { Gun: { } gun } => HangarDescriptions.GunProse(strings, gun.Calibre),
            _ => string.Empty,
        };
    }

    /// <summary>The data file's key for <paramref name="item"/> (<see cref="CareerMarketTexts"/>).</summary>
    public static string TextKey(MarketItem item) => item switch
    {
        { Rounds: { } line } => "ammo:" + line.Kind,
        { Rocket: { } id } => "rocket:" + id,
        { Gun: { } gun } => "gun:" + gun.Calibre.ToString(CultureInfo.InvariantCulture),
        { Engine: { } engine } => "engine:" + EngineKey(engine),
        { Crate: { } kind } => "cargo:" + kind,
        _ => string.Empty,
    };

    /// <summary>The item's figures off the shipped weapons, each with its share of the most any weapon of its class has. A
    /// round has its armour and health damage and fire rate, a gun its slug round's, a rocket its damage and blast. None for
    /// an engine or a crate, or where <paramref name="weapon"/> knows no such weapon.</summary>
    public static List<(string Label, string Figure, float Share)> Stats(MarketItem item, Func<string, WeaponDef?> weapon)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(weapon);
        var stats = new List<(string, string, float)>();
        var (id, peers) = item switch
        {
            { Rounds: { } line } => (SortieOrder.GunWeapon(line.Calibre, line.Kind), RoundWeapons()),
            { Gun: { } gun } => (SortieOrder.GunWeapon(gun.Calibre, AmmoKind.Slug), RoundWeapons()),
            { Rocket: { } rocket } => (rocket, CareerTunes.Default.Market.RocketPrices.Keys),
            _ => (null, Enumerable.Empty<string>()),
        };
        if (id == null || weapon(id) is not { } def)
        {
            return stats;
        }

        var all = peers.Select(weapon).OfType<WeaponDef>().ToList();
        Add(Lines.Text("career_market.armour_damage"), def.ArmorDamage, all.Max(w => w.ArmorDamage ?? 0f), string.Empty);
        Add(Lines.Text("career_market.health_damage"), def.HealthDamage, all.Max(w => w.HealthDamage ?? 0f), string.Empty);
        if (item.Rocket == null)
        {
            Add(Lines.Text("career_market.fire_rate"), def.FireRate, all.Max(w => w.FireRate), Lines.Text("career_market.a_second"));
        }
        else
        {
            Add(Lines.Text("career_market.blast"), def.ImpactProximity, all.Max(w => w.ImpactProximity ?? 0f), " m");
        }

        return stats;

        void Add(string label, float? value, float most, string unit)
        {
            if (value is { } v)
            {
                stats.Add((label, v.ToString("0.##", CultureInfo.InvariantCulture) + unit, most > 0f ? Math.Clamp(v / most, 0f, 1f) : 0f));
            }
        }
    }

    /// <summary>The gang's planes <paramref name="item"/> fits: rounds the planes mounting their calibre, rockets the
    /// planes with a hardpoint, an engine the planes of its size. Null where every plane or none is the answer (a gun, a crate).</summary>
    public static List<string>? Fits(CareerState state, MarketItem item)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(item);
        Func<PlaneInstance, bool>? fits = item switch
        {
            { Rounds: { } line } => p => p.Build.Guns.Any(g => g.Calibre == line.Calibre),
            { Rocket: not null } => p => p.Build.LeftHardpoints + p.Build.RightHardpoints > 0,
            { Engine: { } engine } => p => engine.Fits(p.Build.Airframe),
            _ => null,
        };
        return fits == null ? null : state.Planes.Where(fits).Select(p => p.Build.Name).ToList();
    }

    private static string Digits(int n) => n.ToString(CultureInfo.InvariantCulture);

    // The broker behind a line and how they stand to the gang, then where a trusting one travels next.
    private static IEnumerable<string> Who(CareerState state, int index)
    {
        if (state.Broker.Of(index) is not { } broker)
        {
            yield break;
        }

        yield return CareerPortContent.Named(state, broker);
        if (state.Broker.NextStop(broker) is { } next)
        {
            yield return Lines.Format("career_market.next_week_in", next.Name);
        }
    }

    private static bool HangarFullFor(CareerState state, MarketItem item) => item.Deal is { Lot.Goods: BrokerGoods.Plane } && state.HangarFull;

    // A deal's lot and its cut: "2 x .50 gun, 30 % off".
    private static string DealName(CareerFeature career, Deal deal) => Lines.Format("career_market.off", LotName(career, deal.Lot), Digits(deal.Discount));

    private static string LotName(CareerFeature career, BrokerLot lot) => lot.Goods switch
    {
        BrokerGoods.Guns => lot.Count > 1 ? Lines.Format("career.count_of", Digits(lot.Count), GunName(new GunStock(lot.Calibre))) : GunName(new GunStock(lot.Calibre)),
        BrokerGoods.Engine => EngineName(lot.Engine),
        BrokerGoods.Rockets => lot.Count > 1 ? Lines.Format("career_market.racks_of", Digits(lot.Count), career.RocketLabel(lot.Rocket!)) : Lines.Format("career_market.rack_of", Digits(lot.Count), career.RocketLabel(lot.Rocket!)),
        _ => Lines.Format("career_market.used_airframe", career.AirframeLabel(lot.Plane.Airframe)),
    };

    // A count in packages of `per`, a nought as a dash.
    private static string Count(int units, int per) => units <= 0 ? "-" : Packages(units, per);

    private static string EngineKey(EngineStock engine) =>
        engine.Size.ToString(CultureInfo.InvariantCulture) + "-" + engine.Id.ToString(CultureInfo.InvariantCulture);

    // Every gun round weapon, slug and the specialists, of every calibre: the class a round's figures are measured against.
    private static IEnumerable<string> RoundWeapons() =>
        from calibre in Enumerable.Range(0, HangarEconomy.GunTable.Length) from kind in Kinds select SortieOrder.GunWeapon(calibre, kind);
}
