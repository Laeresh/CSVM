using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>One line REARM buys (<see cref="Market.RearmLines"/>): a round's line or a rocket, and the whole packages (racks)
/// the chosen loads lack. <c>Short</c> says why the shelf or the cash cannot cover it, null when bought.</summary>
public readonly record struct RearmLine(AmmoLine? Rounds, string? Rocket, int Packages, int Cost, string? Short);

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
    /// for every hold part, a gun or an engine.</summary>
    public bool BrokerInPort => BrokerAt(_career.Voyage.Moored);

    /// <summary>The trader's markup, in percent, on every plane the moored port sells this week (<see cref="PlaneMarkupOf"/>).</summary>
    public int PlaneMarkup => PlaneMarkupOf(_career.Voyage.PortAt(_career.Voyage.Moored.Id)!.Seed, _career.Week, Tunes);

    /// <summary>Why REARM buys nothing at all, null while it may: the market is closed while raiders hold the trip (B14).</summary>
    public string? RearmRefusal => _career.Voyage.Held != null ? Lines.Text("career.the_zeppelin_is_under") : null;

    /// <summary>The crates the cargo hold has room for.</summary>
    public int CargoRoom => Math.Max(0, _career.Zeppelin.CargoHoldCap - _career.Spoils.CrateCount);

    private CareerTunes Tunes => _career.Tunes;

    private Hold Hold => _career.Hold;

    /// <summary>Whether a broker is at <paramref name="port"/> this week; C22's port page reads it.</summary>
    public bool BrokerAt(Port port) => _brokers.Contains((port ?? throw new ArgumentNullException(nameof(port))).Id);

    /// <summary>What the gang pays for something the catalogue prices at <paramref name="catalogue"/>,
    /// less the best fit quartermaster's cut by skill, times the moored port owner's <see cref="CareerTunes.StandingPriceFactors"/>.
    /// The economy's <see cref="CareerTunes.CostScale"/> multiplies it too. Every price at the port's shelf and market goes through here.</summary>
    public int BuyPrice(int catalogue) => (int)Math.Round(
        catalogue * (1 - (Tunes.QuartermasterBuyCutPerSkill * QuartermasterSkill())) * Tunes.StandingPriceFactors[_career.Standing.TierOf(_career.Voyage.Moored.Nation, Tunes)] * Tunes.CostScale,
        MidpointRounding.AwayFromZero);

    /// <summary>What the port pays for something the catalogue prices at <paramref name="catalogue"/>:
    /// the tunes' sell rate, times their damaged share for a damaged part. The best fit quartermaster
    /// raises it by skill. A <paramref name="part"/>, a gun or an engine, fetches the broker's rate while one is in
    /// port; rounds and rockets never do. Every sale goes through here.</summary>
    public int SellPrice(int catalogue, bool damaged = false, bool part = false) => (int)Math.Round(
        catalogue * (part && BrokerInPort ? Tunes.BrokerSellRate : Tunes.SellRate) * (damaged ? Tunes.DamagedSellShare : 1.0)
        * (1 + (Tunes.QuartermasterSellRisePerSkill * QuartermasterSkill())),
        MidpointRounding.AwayFromZero);

    /// <summary>How many of <paramref name="available"/> things at <paramref name="each"/> the cash covers: BUY ALL's count.</summary>
    public int Affordable(int each, int available) =>
        Math.Clamp(each <= 0 ? available : _career.Ledger.Cash / each, 0, Math.Max(0, available));

    /// <summary>What one package of <paramref name="line"/> costs: <see cref="PortShelf.PackagePrice"/> at <see cref="BuyPrice"/>.</summary>
    public int PackageBuyPrice(AmmoLine line) => BuyPrice(PortShelf.PackagePrice(line, Tunes));

    /// <summary>What one rack of <paramref name="weaponId"/> costs: <see cref="PortShelf.RackPrice"/> at <see cref="BuyPrice"/>.</summary>
    public int RackBuyPrice(string weaponId) => BuyPrice(PortShelf.RackPrice(weaponId, Tunes));

    /// <summary>Buys <paramref name="packages"/> packages of specialist rounds into the hold (<see cref="PortShelf.RoundsPerPackage"/>).
    /// Refused, changing nothing, when the shelf lacks them or cash cannot cover them.</summary>
    public bool BuyRounds(AmmoLine line, int packages)
    {
        var shelf = _career.Voyage.Shelf;
        int rounds = packages * PortShelf.RoundsPerPackage(line.Calibre);
        if (packages <= 0 || packages > shelf.PackagesOf(line)
            || !_career.Pay(LedgerCategory.Ammunition, packages * PackageBuyPrice(line), Describe(line, rounds)))
        {
            return false;
        }

        shelf.TakeRounds(line, rounds);
        Hold.AddRounds(line, rounds);
        return true;
    }

    /// <summary>Buys <paramref name="racks"/> racks of rockets into the hold (<see cref="CareerTunes.RocketRack"/>), refused as
    /// <see cref="BuyRounds"/> is.</summary>
    public bool BuyRockets(string weaponId, int racks)
    {
        var shelf = _career.Voyage.Shelf;
        int count = racks * Tunes.RocketRack(weaponId);
        if (racks <= 0 || racks > shelf.RacksOf(weaponId, Tunes)
            || !_career.Pay(LedgerCategory.Ammunition, racks * RackBuyPrice(weaponId), FormattableString.Invariant($"{count} x {weaponId}")))
        {
            return false;
        }

        shelf.TakeRockets(weaponId, count);
        Hold.AddRockets(weaponId, count);
        return true;
    }

    /// <summary>
    /// What <see cref="Rearm"/> buys for the flying <paramref name="seats"/> (#462). A line's claims are summed over the seats,
    /// as <see cref="SortieOrder.Create"/> claims them in seat order. What passes the hold is bought in whole packages (racks)
    /// at <see cref="PackageBuyPrice"/> (<see cref="RackBuyPrice"/>). Slug is never bought. A line the shelf or
    /// the cash left after the lines before it cannot cover whole names why and is not bought. Empty under <see cref="RearmRefusal"/>.
    /// </summary>
    public IReadOnlyList<RearmLine> RearmLines(IReadOnlyList<SeatPick> seats, Func<string, int> cluster, IReadOnlyList<CustomPlaneDef?>? loans = null)
    {
        ArgumentNullException.ThrowIfNull(seats);
        ArgumentNullException.ThrowIfNull(cluster);
        var lines = new List<RearmLine>();
        if (RearmRefusal != null)
        {
            return lines;
        }

        var shelf = _career.Voyage.Shelf;
        int cash = _career.Ledger.Cash;
        foreach (var want in seats.SelectMany(s => Claims(s, cluster, loans)).GroupBy(w => (w.Line, w.Rocket), w => w.Count))
        {
            var (line, rocket) = want.Key;
            int lacking = want.Sum() - (line is { } held ? Hold.RoundsOf(held) : Hold.RocketsOf(rocket!));
            if (lacking <= 0)
            {
                continue;
            }

            int per = line is { } l ? PortShelf.RoundsPerPackage(l.Calibre) : Tunes.RocketRack(rocket!);
            int packages = (lacking + per - 1) / per;
            int cost = packages * (line is { } priced ? PackageBuyPrice(priced) : RackBuyPrice(rocket!));
            string? why = packages > (line is { } stocked ? shelf.PackagesOf(stocked) : shelf.RacksOf(rocket!, Tunes)) ? Lines.Text("career_market.the_shelf_is_short")
                : cost > cash ? Lines.Text("career_market.the_cash_is_short") : null;
            cash -= why == null ? cost : 0;
            lines.Add(new RearmLine(line, rocket, packages, cost, why));
        }

        return lines;
    }

    /// <summary>REARM: buys each <see cref="RearmLines"/> line that names no shortfall through <see cref="BuyRounds"/> or
    /// <see cref="BuyRockets"/>, so price, ledger line and shelf are the Market tab's. Returns the lines.</summary>
    public IReadOnlyList<RearmLine> Rearm(IReadOnlyList<SeatPick> seats, Func<string, int> cluster, IReadOnlyList<CustomPlaneDef?>? loans = null)
    {
        var lines = RearmLines(seats, cluster, loans);
        foreach (var line in lines.Where(l => l.Short == null))
        {
            _ = line.Rounds is { } rounds ? BuyRounds(rounds, line.Packages) : BuyRockets(line.Rocket!, line.Packages);
        }

        return lines;
    }

    /// <summary>What <see cref="BuyAirframe"/> charges for <paramref name="airframe"/> in <paramref name="fit"/>:
    /// the stock-fitted plane's <see cref="PlaneInstance.WholeValue"/> at <see cref="BuyPrice"/>, <see cref="MarkedUp"/>.</summary>
    public int PlaneBuyPrice(int airframe, LoadoutDef? fit = null) => MarkedUp(BuyPrice(new PlaneInstance(CareerState.Starter(airframe, 0, fit)).WholeValue));

    /// <summary><paramref name="price"/> with the moored port's <see cref="PlaneMarkup"/> on it; only a plane the port sells
    /// takes it.</summary>
    public int MarkedUp(int price) => (int)Math.Round(price * (1 + (PlaneMarkup / 100.0)), MidpointRounding.AwayFromZero);

    /// <summary>Buys a shelf <paramref name="airframe"/> into the gang's planes in its type's stock fit, the
    /// <see cref="CareerState.Starter"/> build of <paramref name="fit"/> a found plane takes. It is gunless
    /// without one and costs <see cref="PlaneBuyPrice"/>. Named <paramref name="type"/> and the lowest
    /// number no plane carries. Null when refused as <see cref="BuyRounds"/> is, or with the hangar deck full.</summary>
    public PlaneInstance? BuyAirframe(int airframe, string type, LoadoutDef? fit = null)
    {
        var shelf = _career.Voyage.Shelf;
        var build = CareerState.Starter(airframe, 0, fit);
        build.Name = _career.FreeName(type);
        var plane = new PlaneInstance(build);
        if (_career.HangarFull || shelf.AirframesOf(airframe) == 0 || !_career.Pay(LedgerCategory.Market, MarkedUp(BuyPrice(plane.WholeValue)), build.Name))
        {
            return null;
        }

        shelf.TakeAirframe(airframe);
        _career.AddPlane(plane);
        return plane;
    }

    /// <summary>Used offer <paramref name="index"/> of the moored shelf as <see cref="BuyUsedPlane"/> delivers it: its
    /// <see cref="UsedOffer.Plane"/> of <paramref name="fit"/>, named <paramref name="type"/> and the lowest number no plane carries.</summary>
    public PlaneInstance UsedPlane(int index, string type, LoadoutDef? fit = null)
    {
        var plane = _career.Voyage.Shelf.Used[index].Plane(fit);
        plane.Build.Name = _career.FreeName(type);
        return plane;
    }

    /// <summary>What <see cref="BuyUsedPlane"/> charges for used <paramref name="plane"/> of stock loadout <paramref name="fit"/>.
    /// It is the whole value at <see cref="BuyPrice"/> less the repair's <see cref="Workshop.ShopQuote(PlaneInstance)"/>, as a
    /// sale prices wear, <see cref="MarkedUp"/>, never under <see cref="UsedPlaneFloor"/>.</summary>
    public int UsedPlaneBuyPrice(PlaneInstance plane, LoadoutDef? fit = null) => Math.Max(
        UsedPlaneFloor((plane ?? throw new ArgumentNullException(nameof(plane))).Build.Airframe, fit),
        MarkedUp(BuyPrice(plane.WholeValue) - _career.Workshop.ShopQuote(plane).Cost));

    /// <summary>The least a used <paramref name="airframe"/> sells for: <see cref="CareerTunes.UsedPlaneFloor"/> of a new one's
    /// <see cref="PlaneBuyPrice"/>, markup and all.</summary>
    public int UsedPlaneFloor(int airframe, LoadoutDef? fit = null) =>
        (int)Math.Round(PlaneBuyPrice(airframe, fit) * Tunes.UsedPlaneFloor, MidpointRounding.AwayFromZero);

    /// <summary>Buys used offer <paramref name="index"/> into the gang's planes exactly as <see cref="UsedPlane"/> shows it,
    /// worn as it is, at <see cref="UsedPlaneBuyPrice"/>. Null when refused as <see cref="BuyAirframe"/> is.</summary>
    public PlaneInstance? BuyUsedPlane(int index, string type, LoadoutDef? fit = null)
    {
        if (index < 0 || index >= _career.Voyage.Shelf.Used.Count)
        {
            return null;
        }

        var plane = UsedPlane(index, type, fit);
        if (_career.HangarFull || !_career.Pay(LedgerCategory.Market, UsedPlaneBuyPrice(plane, fit), plane.Build.Name))
        {
            return null;
        }

        _career.Voyage.Shelf.TakeUsed(index);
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

    /// <summary>Buys <paramref name="count"/> of <paramref name="engine"/> into the hold, refused as <see cref="BuyRounds"/> is.</summary>
    public bool BuyEngine(EngineStock engine, int count = 1)
    {
        var shelf = _career.Voyage.Shelf;
        engine = engine.As(false);
        if (count <= 0 || count > shelf.EnginesOf(engine)
            || !_career.Pay(LedgerCategory.Market, count * BuyPrice(engine.CataloguePrice), Describe(engine, count)))
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            shelf.TakeEngine(engine);
        }

        Hold.AddEngines(engine, count);
        return true;
    }

    /// <summary>What the port pays for <paramref name="rounds"/> rounds of <paramref name="line"/>: their share of a
    /// package's <see cref="SellPrice"/>, so a part-package sells pro rata.</summary>
    public int RoundsSalePrice(AmmoLine line, int rounds) => (int)Math.Round(
        (double)rounds * SellPrice(PortShelf.PackagePrice(line, Tunes)) / PortShelf.RoundsPerPackage(line.Calibre), MidpointRounding.AwayFromZero);

    /// <summary>What the port pays for <paramref name="count"/> rockets of <paramref name="weaponId"/>.</summary>
    public int RocketsSalePrice(string weaponId, int count) => count * SellPrice(Tunes.RocketPrice(weaponId));

    /// <summary>Sells <paramref name="packages"/> packages of specialist rounds out of the hold, the last whatever is left
    /// when the hold has less, so <see cref="int.MaxValue"/> sells them all. Slug is never sold (career-loop decision 42);
    /// refused, too, when the hold has none.</summary>
    public bool SellRounds(AmmoLine line, int packages)
    {
        int rounds = (int)Math.Min(Hold.RoundsOf(line), (long)Math.Max(0, packages) * PortShelf.RoundsPerPackage(line.Calibre));
        if (line.Kind == AmmoKind.Slug || rounds <= 0)
        {
            return false;
        }

        Hold.TakeRounds(line, rounds);
        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, RoundsSalePrice(line, rounds), Describe(line, rounds));
        return true;
    }

    /// <summary>Sells <paramref name="racks"/> racks of rockets out of the hold as <see cref="SellRounds"/> does, the last
    /// a part-rack when the hold has less.</summary>
    public bool SellRockets(string weaponId, int racks)
    {
        int count = (int)Math.Min(Hold.RocketsOf(weaponId), (long)Math.Max(0, racks) * Tunes.RocketRack(weaponId));
        if (count <= 0)
        {
            return false;
        }

        Hold.TakeRockets(weaponId, count);
        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, RocketsSalePrice(weaponId, count), FormattableString.Invariant($"{count} x {weaponId}"));
        return true;
    }

    /// <summary>Sells <paramref name="count"/> loose guns out of the hold, a damaged one at the damaged price. A broker in port
    /// pays its rate for every one. Refused when the hold lacks them.</summary>
    public bool SellGuns(GunStock guns, int count)
    {
        if (count <= 0 || count > Hold.GunsOf(guns))
        {
            return false;
        }

        Hold.TakeGuns(guns, count);
        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, count * SellPrice(guns.CataloguePrice, guns.Damaged, part: true), Describe(guns, count));
        return true;
    }

    /// <summary>Sells <paramref name="count"/> loose engines out of the hold, as <see cref="SellGuns"/> does.</summary>
    public bool SellEngine(EngineStock engine, int count = 1)
    {
        if (count <= 0 || count > Hold.EnginesOf(engine))
        {
            return false;
        }

        Hold.TakeEngines(engine, count);
        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, count * SellPrice(engine.CataloguePrice, engine.Damaged, part: true), Describe(engine, count));
        return true;
    }

    /// <summary>Whether <see cref="SellPlane"/> takes plane <paramref name="index"/>: another plane can fly.</summary>
    public bool CanSellPlane(int index) =>
        index >= 0 && index < _career.Planes.Count && _career.Planes.Where((_, i) => i != index).Any(p => p.CanFly);

    /// <summary>What the port pays for plane <paramref name="index"/> in <see cref="SellPlane"/>.</summary>
    public int PlaneSalePrice(int index) => PlaneSalePrice(_career.Planes[index]);

    /// <summary>What the port pays for <paramref name="plane"/>, the gang's or a found one: its
    /// <see cref="PlaneInstance.WholeValue"/> at <see cref="SellPrice"/> less its repair's
    /// <see cref="Workshop.ShopQuote(PlaneInstance)"/>. Wear costs exactly what mending it would, and
    /// a wreck whose quote passes its value sells for nothing.</summary>
    public int PlaneSalePrice(PlaneInstance plane) =>
        Math.Max(0, SellPrice((plane ?? throw new ArgumentNullException(nameof(plane))).WholeValue) - _career.Workshop.ShopQuote(plane).Cost);

    /// <summary>
    /// Sells plane <paramref name="index"/> whole, with everything fitted, at <see cref="PlaneSalePrice(int)"/>;
    /// nothing goes to the hold. Refused when no other plane could then fly, so a sale never grounds the
    /// gang. Later planes move down one index.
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

    /// <summary>One crate of the moored port's cheap <paramref name="kind"/> (#465): its own <see cref="Cargo.PortPrice"/> at
    /// <see cref="BuyPrice"/>. It is never under <see cref="CargoPrice"/>, so buying and selling back at one port never pays.</summary>
    public int CargoBuyPrice(GoodsKind kind) => Math.Max(BuyPrice(Cargo.PortPrice(kind, _career.Voyage.Moored, Tunes)), CargoPrice(kind));

    /// <summary>What <paramref name="count"/> loose rations cost at the moored port: their share of a grain crate's <see cref="CargoBuyPrice"/>.</summary>
    public int RationsPrice(int count)
    {
        var (goods, rations) = Tunes.CrateRations[0];
        return (int)Math.Round((double)count * CargoBuyPrice(goods) / rations, MidpointRounding.AwayFromZero);
    }

    /// <summary>Buys <paramref name="count"/> crates of <paramref name="kind"/> off the moored shelf into the cargo hold at
    /// <see cref="CargoBuyPrice"/>, a <see cref="LedgerCategory.Market"/> line. Refused as <see cref="BuyRounds"/> is, with
    /// no room in the hold, or while raiders hold the trip.</summary>
    public bool BuyCargo(GoodsKind kind, int count)
    {
        var shelf = _career.Voyage.Shelf;
        if (count <= 0 || count > shelf.CratesOf(kind) || count > CargoRoom || _career.Voyage.Held != null
            || !_career.Pay(LedgerCategory.Market, count * CargoBuyPrice(kind), FormattableString.Invariant($"{count} x {kind} crate")))
        {
            return false;
        }

        shelf.TakeCrates(kind, count);
        _career.Spoils.StowCrates(kind, count);
        return true;
    }

    /// <summary>Whether a broker turns up at the port of <paramref name="portSeed"/> (<see cref="PortState.Seed"/>)
    /// for <paramref name="week"/>, at <see cref="CareerTunes.BrokerChance"/>. Pure in the seed and the week.</summary>
    internal static bool RollsBroker(ulong portSeed, int week, CareerTunes tunes) =>
        CareerDice.For(portSeed, "broker", week).Unit(0) < tunes.BrokerChance;

    /// <summary>The trader's markup, in percent, on every plane the port of <paramref name="portSeed"/> sells in
    /// <paramref name="week"/>, a whole percent in the tunes' band. Its own stream moves no other draw. Pure in the
    /// seed and the week, so it changes as the payday restocks the shelf and needs no save.</summary>
    internal static int PlaneMarkupOf(ulong portSeed, int week, CareerTunes tunes) =>
        CareerDice.For(portSeed, "plane-markup", week).Range(0, tunes.PlaneMarkupMin, tunes.PlaneMarkupMax);

    /// <summary>Puts a broker at <paramref name="port"/> for this week; the store's seam.</summary>
    internal void RestoreBroker(Port port) => _brokers.Add(port.Id);

    /// <summary>Each port's restock rolls whether a broker is there this week: the hub's new career and its payday.</summary>
    internal void RollBrokers()
    {
        _brokers.Clear();
        _brokers.UnionWith(_career.Voyage.Ports.Where(p => RollsBroker(p.Seed, _career.Week, Tunes)).Select(p => p.Port.Id));
    }

    /// <summary>A plane's sale, the gang's or a found one, whole: it leaves the gang and the queue at
    /// <see cref="PlaneSalePrice(PlaneInstance)"/>. No part goes to the hold; stripping is the Hangar's.</summary>
    internal void SellOff(PlaneInstance plane)
    {
        int price = PlaneSalePrice(plane);
        _career.RemovePlane(plane);
        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, price, plane.Build.Name);
    }

    private static string Describe(AmmoLine line, int rounds) =>
        FormattableString.Invariant($"{rounds} x .{(line.Calibre + 3) * 10} {line.Kind}");

    private static string Describe(GunStock guns, int count) =>
        FormattableString.Invariant($"{count} x .{HangarEconomy.Calibre(guns.Calibre)} gun{(guns.Damaged ? ", damaged" : string.Empty)}");

    private static string Describe(EngineStock engine, int count) =>
        FormattableString.Invariant($"{count} x engine {engine.Id}, size {engine.Size}{(engine.Damaged ? ", damaged" : string.Empty)}");

    // One seat's specialist claims on the hold as SortieOrder.Create makes them: each gun group's full load, each pylon's rack.
    // A loan seat's build is its loan's, not a hangar plane's.
    private IEnumerable<(AmmoLine? Line, string? Rocket, int Count)> Claims(SeatPick seat, Func<string, int> cluster, IReadOnlyList<CustomPlaneDef?>? loans)
    {
        var build = seat.Plane >= 0 ? _career.Planes[seat.Plane].Build : loans![SortieOrder.LoanSeat(seat.Plane)]!;
        for (int g = 0; g < seat.Guns.Count && g < CustomPlaneDef.GunSlots; g++)
        {
            if (seat.Guns[g] != AmmoKind.Slug && build.Guns[g].Calibre is { } calibre)
            {
                yield return (new AmmoLine(calibre, seat.Guns[g]), null, SortieOrder.FullLoad(build.Guns[g], seat.Guns[g], cluster));
            }
        }

        for (int c = 0; c < seat.Pylons.Count && c < CustomPlaneDef.MaxHardpointsPerWing * 2; c++)
        {
            if (seat.Pylons[c] is { } rocket && SortieOrder.HasPylon(build, c))
            {
                yield return (null, rocket, cluster(rocket));
            }
        }
    }

    // The best fit quartermaster's skill, 0 without one, when the catalogue prices stand (wingmen-market decision 25).
    private int QuartermasterSkill() =>
        _career.Hands.Crew.Where(c => c.Role == CrewRole.Quartermaster && c.IsFit).Select(c => c.Skill).DefaultIfEmpty(0).Max();
}
