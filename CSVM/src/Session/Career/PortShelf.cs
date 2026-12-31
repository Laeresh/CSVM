using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;

namespace CSVM.Session.Career;

/// <summary>A used plane on a port's shelf (#445): its airframe and the seed its fit and wear roll from. The
/// plane bought is therefore the plane shown, and the save keeps only these two.</summary>
public readonly record struct UsedOffer(int Airframe, ulong Seed)
{
    /// <summary>The stream that picks the week's used offers and seeds each one's roll, apart from the market's.</summary>
    internal const string Stream = "used-plane";

    /// <summary>
    /// The plane on offer, pure in the seed and <paramref name="fit"/>. The <see cref="CareerState.Starter"/> build
    /// has one or two parts swapped (engine, a gun, an armour zone, hardpoints) for others the hangar fits. It is
    /// then worn. The wear depth is a squared draw, so most offers are lightly worn. Each zone loses up to that share
    /// of its armour. The engine and each gun are damaged at the depth squared, so a few come grounded.
    /// </summary>
    public PlaneInstance Plane(LoadoutDef? fit)
    {
        var dice = CareerDice.For(Seed, "used-fit");
        var build = CareerState.Starter(Airframe, 0, fit);
        int draw = 0;
        var kinds = new List<int> { 0, 1, 2, 3 };
        for (int swaps = dice.Range(draw++, 1, 2); swaps > 0; swaps--)
        {
            int kind = kinds[dice.Range(draw++, 0, kinds.Count - 1)];
            kinds.Remove(kind);
            var options = Swaps(build, kind).Where(swap => Fits(build, swap)).ToList();
            if (options.Count > 0)
            {
                options[dice.Range(draw++, 0, options.Count - 1)](build);
            }
        }

        var plane = new PlaneInstance(build);
        double depth = Math.Pow(dice.Unit(draw++), 2);
        foreach (var zone in Enum.GetValues<ArmourZone>())
        {
            plane.SetZoneDamage(zone, dice.Range(draw++, 0, (int)Math.Round(plane.ZoneCapacity(zone) * depth, MidpointRounding.AwayFromZero)));
        }

        if (build.Engine != CustomPlaneDef.EngineNone && dice.Unit(draw++) < depth * depth)
        {
            plane.DamagedParts |= PlaneParts.Engine;
        }

        for (int slot = 0; slot < CustomPlaneDef.GunSlots; slot++)
        {
            if (!build.Guns[slot].IsEmpty && dice.Unit(draw++) < depth * depth)
            {
                plane.DamagedParts |= PlaneInstance.GunPart(slot);
            }
        }

        return plane;
    }

    // Every other part of one kind the hangar's lists offer: an engine id, a gun in one slot, a zone's presses or
    // the hardpoints. The wings take one count of each together, as the ARMOR tab sets them.
    private static IEnumerable<Action<CustomPlaneDef>> Swaps(CustomPlaneDef build, int kind) => kind switch
    {
        0 => Enumerable.Range(0, CustomPlaneDef.EngineNone).Where(id => id != build.Engine).Select(id => (Action<CustomPlaneDef>)(b => b.Engine = id)),
        1 => from slot in Enumerable.Range(0, CustomPlaneDef.GunSlots)
             from calibre in Enumerable.Range(0, CustomPlaneDef.MaxCalibre + 1)
             from twin in new[] { false, true }
             let gun = new GunChoice(calibre, twin)
             where gun != build.Guns[slot]
             select (Action<CustomPlaneDef>)(b => b.Guns[slot] = gun),
        2 => Enumerable.Range(0, CustomPlaneDef.MaxArmourUnits + 1).SelectMany(p => new Action<CustomPlaneDef>?[]
            {
                p != build.ArmourNose ? b => b.ArmourNose = p : null,
                p != build.ArmourTail ? b => b.ArmourTail = p : null,
                p != build.ArmourLeftWing || p != build.ArmourRightWing ? b => b.ArmourLeftWing = b.ArmourRightWing = p : null,
            }).OfType<Action<CustomPlaneDef>>(),
        _ => Enumerable.Range(0, CustomPlaneDef.MaxHardpointsPerWing + 1).Where(n => n != build.LeftHardpoints || n != build.RightHardpoints)
            .Select(n => (Action<CustomPlaneDef>)(b => b.LeftHardpoints = b.RightHardpoints = n)),
    };

    // Whether the hangar would fit the swap to the build as it stands (Workshop.Overweight), so it could refit the
    // stock plane into this one. It is tried in place and put back, since a copy per option would be a serialisation each.
    private static bool Fits(CustomPlaneDef build, Action<CustomPlaneDef> swap)
    {
        var guns = (GunChoice[])build.Guns.Clone();
        var keep = (build.Engine, build.ArmourNose, build.ArmourTail, build.ArmourLeftWing, build.ArmourRightWing, build.LeftHardpoints, build.RightHardpoints);
        int weight = HangarEconomy.Price(build, null).Total.Weight;
        swap(build);
        bool fits = !Workshop.Overweight(build, weight);
        (build.Engine, build.ArmourNose, build.ArmourTail, build.ArmourLeftWing, build.ArmourRightWing, build.LeftHardpoints, build.RightHardpoints) = keep;
        guns.CopyTo(build.Guns, 0);
        return fits;
    }
}

/// <summary>
/// The port's shelf, rolled each payday so a market can run out. Slug is not sold: every gun carries
/// it without limit (career-loop decision 42). Specialist rounds and rockets sell in packages, one fill each
/// (<see cref="RoundsPerPackage"/>, <see cref="MarketTunes.RocketRack"/>), counted in rounds and rockets. The
/// market beside it offers bare airframes, rolled by the catalogue's availability, and guns and
/// engines. Prices and the money are <see cref="CareerState"/>'s; the shelf only holds the stock.
/// </summary>
public sealed class PortShelf
{
    /// <summary>Rounds in one lot, the unit the tunes price rounds by (<see cref="LotPrice"/>).</summary>
    public const int RoundsPerLot = 100;

    /// <summary>The rounds the shelf sells: every kind but slug.</summary>
    internal static readonly AmmoKind[] SpecialistKinds = { AmmoKind.DumDum, AmmoKind.ArmourPiercing, AmmoKind.Magnesium };

    private readonly Dictionary<AmmoLine, int> _rounds = new();
    private readonly Dictionary<string, int> _rockets = new(StringComparer.Ordinal);
    private readonly Dictionary<int, int> _airframes = new();
    private readonly Dictionary<int, int> _guns = new();
    private readonly Dictionary<EngineStock, int> _engines = new();
    private readonly List<UsedOffer> _used = new();
    private readonly Dictionary<GoodsKind, int> _goods = new();

    public IEnumerable<KeyValuePair<AmmoLine, int>> SpecialistStock =>
        _rounds.OrderBy(p => p.Key.Calibre).ThenBy(p => p.Key.Kind);

    public IEnumerable<KeyValuePair<string, int>> RocketStock => _rockets.OrderBy(p => p.Key, StringComparer.Ordinal);

    /// <summary>New airframes on offer, each sold in its stock fit, by stock airframe id.</summary>
    public IEnumerable<KeyValuePair<int, int>> Airframes => _airframes.Where(p => p.Value > 0).OrderBy(p => p.Key);

    /// <summary>Used planes on offer (#445), each its own plane, drawn out of the week's airframes.</summary>
    public IReadOnlyList<UsedOffer> Used => _used;

    /// <summary>Guns on offer by calibre row, one count a barrel.</summary>
    public IEnumerable<KeyValuePair<int, int>> Guns => _guns.Where(p => p.Value > 0).OrderBy(p => p.Key);

    /// <summary>Engines on offer, every one whole.</summary>
    public IEnumerable<KeyValuePair<EngineStock, int>> Engines =>
        _engines.Where(p => p.Value > 0).OrderBy(p => p.Key.Size).ThenBy(p => p.Key.Id);

    /// <summary>Crates of the port's cheap goods on offer (#465), by goods, a good sold out at zero.</summary>
    public IEnumerable<KeyValuePair<GoodsKind, int>> Goods => _goods.OrderBy(p => p.Key);

    /// <summary>Rounds in one package of <paramref name="calibre"/>: a twin mount's full load, the catalogue's magazine.
    /// It is the gun weapon's <c>CLUSTER_SIZE</c>, every kind alike (<c>docs/formats/weapons.md</c>). A single mount flies
    /// half of it, as <see cref="SortieOrder.FullLoad"/> loads.</summary>
    public static int RoundsPerPackage(int calibre) =>
        HangarEconomy.GunTable[Math.Clamp(calibre, 0, HangarEconomy.GunTable.Length - 1)].Magazine;

    /// <summary>The catalogue price of one package of <paramref name="line"/>, its rounds at <see cref="LotPrice"/>.</summary>
    public static int PackagePrice(AmmoLine line, CareerTunes tunes) => LotPrice(line, tunes) * RoundsPerPackage(line.Calibre) / RoundsPerLot;

    /// <summary>The catalogue price of one rack of <paramref name="weaponId"/>, its rockets at <see cref="MarketTunes.RocketPrice"/>.</summary>
    public static int RackPrice(string weaponId, CareerTunes tunes) => tunes.Market.RocketRack(weaponId) * tunes.Market.RocketPrice(weaponId);

    /// <summary>The catalogue price of one lot of <paramref name="line"/>.</summary>
    public static int LotPrice(AmmoLine line, CareerTunes tunes) =>
        tunes.Market.RoundPricePer100[Math.Clamp(line.Calibre, 0, tunes.Market.RoundPricePer100.Count - 1)] * tunes.Market.KindPriceFactor[line.Kind];

    /// <summary>The catalogue value of <paramref name="rounds"/> rounds of <paramref name="line"/>; slug, never sold, has none.</summary>
    public static double RoundsValue(AmmoLine line, int rounds, CareerTunes tunes) =>
        tunes.Market.KindPriceFactor.ContainsKey(line.Kind) ? (double)rounds * LotPrice(line, tunes) / RoundsPerLot : 0;

    /// <summary>Whole packages of <paramref name="line"/> on the shelf; slug, never stocked, answers 0.</summary>
    public int PackagesOf(AmmoLine line) => Hold.CountOf(_rounds, line) / RoundsPerPackage(line.Calibre);

    /// <summary>Whole racks of <paramref name="weaponId"/> on the shelf.</summary>
    public int RacksOf(string weaponId, CareerTunes tunes) => Hold.CountOf(_rockets, weaponId) / tunes.Market.RocketRack(weaponId);

    public int RocketsOf(string weaponId) => Hold.CountOf(_rockets, weaponId);

    public int AirframesOf(int airframe) => Hold.CountOf(_airframes, airframe);

    public int GunsOf(int calibre) => Hold.CountOf(_guns, calibre);

    public int EnginesOf(EngineStock engine) => Hold.CountOf(_engines, engine.As(false));

    public int CratesOf(GoodsKind kind) => Hold.CountOf(_goods, kind);

    /// <summary>Rolls the week's stock, replacing what was left, <paramref name="cheap"/>'s crates among it. Pure in the seed
    /// and the week. Every count rolled is then times <paramref name="stock"/>, the owner's standing factor, so the draws never move.</summary>
    public void Restock(ulong careerSeed, int week, CareerTunes tunes, double stock = 1.0, IReadOnlyList<GoodsKind>? cheap = null)
    {
        RestockGoods(careerSeed, week, cheap, tunes, stock);
        _rounds.Clear();
        _rockets.Clear();
        var dice = CareerDice.For(careerSeed, "shelf", week);
        int draw = 0;
        for (int calibre = 0; calibre < tunes.Market.RoundPricePer100.Count; calibre++)
        {
            foreach (var kind in SpecialistKinds)
            {
                int packages = dice.Range(draw++, 0, tunes.Market.MaxRoundPackages);
                if (packages > 0)
                {
                    _rounds[new AmmoLine(calibre, kind)] = packages * RoundsPerPackage(calibre);
                }
            }
        }

        foreach (string id in tunes.Market.RocketPrices.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            int racks = dice.Range(draw++, 0, tunes.Market.MaxRocketRacks);
            if (racks > 0)
            {
                _rockets[id] = racks * tunes.Market.RocketRack(id);
            }
        }

        Scale(_rounds, stock, line => RoundsPerPackage(line.Calibre));
        Scale(_rockets, stock, tunes.Market.RocketRack);
        RestockMarket(careerSeed, week, tunes, stock);
    }

    /// <summary>Rolls the week's airframes, guns and engines on a stream of their own, so the
    /// ammunition stock rolls as it did before the market. Pure in the seed and the week; scaled as <see cref="Restock"/> is.</summary>
    public void RestockMarket(ulong careerSeed, int week, CareerTunes tunes, double stock = 1.0)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        _airframes.Clear();
        _guns.Clear();
        _engines.Clear();
        var dice = CareerDice.For(careerSeed, "market", week);
        int draw = 0;

        // Availability is the original's campaign-progress threshold, so a low one is a common airframe.
        int rarest = HangarEconomy.Airframes.Max(a => a.Availability);
        var weights = HangarEconomy.Airframes.Select(a => rarest + 1 - a.Availability).ToArray();
        for (int i = 0; i < tunes.Market.MarketAirframes; i++)
        {
            int roll = dice.Range(draw++, 0, weights.Sum() - 1);
            int airframe = 0;
            while (roll >= weights[airframe])
            {
                roll -= weights[airframe++];
            }

            Hold.Add(_airframes, airframe, 1);
        }

        for (int calibre = 0; calibre < HangarEconomy.GunTable.Length; calibre++)
        {
            Hold.Add(_guns, calibre, dice.Range(draw++, 0, tunes.Market.MaxMarketGuns));
        }

        for (int i = 0; i < tunes.Market.MarketEngines; i++)
        {
            int size = dice.Range(draw++, 0, EngineStock.Sizes - 1);
            Hold.Add(_engines, new EngineStock(size, dice.Range(draw++, 0, HangarEconomy.EngineCostOffsets.Length - 1)), 1);
        }

        Scale(_airframes, stock, _ => 1);
        Scale(_guns, stock, _ => 1);
        Scale(_engines, stock, _ => 1);

        // The used share comes out of the scaled airframes on a stream of its own, so the market's draws never move.
        _used.Clear();
        foreach (int airframe in _airframes.Keys.Order().ToList())
        {
            var used = CareerDice.For(careerSeed, UsedOffer.Stream, week, airframe);
            for (int copy = 0, copies = _airframes[airframe]; copy < copies; copy++)
            {
                if (used.Unit(2 * copy) < tunes.Market.UsedPlaneShare)
                {
                    _airframes[airframe]--;
                    _used.Add(new UsedOffer(airframe, used.Next((2 * copy) + 1)));
                }
            }
        }
    }

    /// <summary>Rolls the week's crates of <paramref name="cheap"/>, the port's cheap goods, from 1 to
    /// <see cref="MarketTunes.MaxGoodsCrates"/> each. A <c>goods</c> stream of their own keeps every other draw. Scaled as
    /// <see cref="Restock"/> is. Every port also stocks that many crates of grain, so a gang can always provision for a trip.</summary>
    public void RestockGoods(ulong careerSeed, int week, IReadOnlyList<GoodsKind>? cheap, CareerTunes tunes, double stock = 1.0)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        _goods.Clear();
        var dice = CareerDice.For(careerSeed, "goods", week);
        for (int i = 0; i < (cheap?.Count ?? 0); i++)
        {
            _goods[cheap![i]] = dice.Range(i, 1, tunes.Market.MaxGoodsCrates);
        }

        Scale(_goods, stock, _ => 1);
        _goods[tunes.CrateRations[0].Goods] = tunes.Market.MaxGoodsCrates;
    }

    /// <summary>Takes <paramref name="count"/> crates of <paramref name="kind"/> off the shelf; false, changing nothing, when it lacks them.</summary>
    public bool TakeCrates(GoodsKind kind, int count) => TakeAll(_goods, kind, count, count);

    /// <summary>Takes <paramref name="rounds"/> rounds off the shelf; false, changing nothing, when it lacks them.</summary>
    public bool TakeRounds(AmmoLine line, int rounds) => TakeAll(_rounds, line, rounds, rounds);

    public bool TakeRockets(string weaponId, int count) => TakeAll(_rockets, weaponId, count, count);

    public bool TakeAirframe(int airframe) => TakeAll(_airframes, airframe, 1, 1);

    /// <summary>Takes used offer <paramref name="index"/> off the shelf; false, changing nothing, when there is none.</summary>
    public bool TakeUsed(int index)
    {
        if (index < 0 || index >= _used.Count)
        {
            return false;
        }

        _used.RemoveAt(index);
        return true;
    }

    public bool TakeGuns(int calibre, int count) => TakeAll(_guns, calibre, count, count);

    public bool TakeEngine(EngineStock engine) => TakeAll(_engines, engine.As(false), 1, 1);

    /// <summary>Restores a saved shelf's ammunition exactly.</summary>
    internal void Restore(IEnumerable<KeyValuePair<AmmoLine, int>> rounds, IEnumerable<KeyValuePair<string, int>> rockets)
    {
        _rounds.Clear();
        _rockets.Clear();
        foreach (var (line, n) in rounds)
        {
            _rounds[line] = n;
        }

        foreach (var (id, n) in rockets)
        {
            _rockets[id] = n;
        }
    }

    /// <summary>Restores a saved market exactly; a save from before used offers has none.</summary>
    internal void RestoreMarket(
        IEnumerable<KeyValuePair<int, int>> airframes, IEnumerable<KeyValuePair<int, int>> guns, IEnumerable<KeyValuePair<EngineStock, int>> engines, IEnumerable<UsedOffer> used)
    {
        _airframes.Clear();
        _guns.Clear();
        _engines.Clear();
        _used.Clear();
        _used.AddRange(used);
        foreach (var (id, n) in airframes)
        {
            _airframes[id] = n;
        }

        foreach (var (calibre, n) in guns)
        {
            _guns[calibre] = n;
        }

        foreach (var (engine, n) in engines)
        {
            _engines[engine.As(false)] = n;
        }
    }

    /// <summary>Restores a saved shelf's crates exactly.</summary>
    internal void RestoreGoods(IEnumerable<KeyValuePair<GoodsKind, int>> goods)
    {
        _goods.Clear();
        foreach (var (kind, n) in goods)
        {
            _goods[kind] = n;
        }
    }

    // Every count times factor in whole units of its key's `unit`, rounded half up; a factor of 1 leaves the roll exact.
    private static void Scale<T>(Dictionary<T, int> stock, double factor, Func<T, int> unit)
        where T : notnull
    {
        foreach (var key in stock.Keys.ToList())
        {
            stock[key] = (int)Math.Round(stock[key] / unit(key) * factor, MidpointRounding.AwayFromZero) * unit(key);
        }
    }

    // Takes exactly `count` (a positive `asked` of the caller's unit), or nothing.
    private static bool TakeAll<T>(Dictionary<T, int> stock, T key, int count, int asked)
        where T : notnull
    {
        if (asked <= 0 || count > Hold.CountOf(stock, key))
        {
            return false;
        }

        stock[key] -= count;
        return true;
    }
}
