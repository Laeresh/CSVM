using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;

namespace CSVM.Session.Career;

/// <summary>
/// The port's shelf, rolled each payday so a market can run out. Slug is not sold: every gun carries
/// it without limit (career-loop decision 42). Specialist rounds sell in lots of a hundred, and rockets singly. The
/// market beside it offers bare airframes, rolled by the catalogue's availability, and guns and
/// engines. Prices and the money are <see cref="CareerState"/>'s; the shelf only holds the stock.
/// </summary>
public sealed class PortShelf
{
    /// <summary>Rounds in one lot, the unit the shelf sells and prices.</summary>
    public const int RoundsPerLot = 100;

    private static readonly AmmoKind[] SpecialistKinds = { AmmoKind.DumDum, AmmoKind.ArmourPiercing, AmmoKind.Magnesium };

    private readonly Dictionary<AmmoLine, int> _rounds = new();
    private readonly Dictionary<string, int> _rockets = new(StringComparer.Ordinal);
    private readonly Dictionary<int, int> _airframes = new();
    private readonly Dictionary<int, int> _guns = new();
    private readonly Dictionary<EngineStock, int> _engines = new();

    public IEnumerable<KeyValuePair<AmmoLine, int>> SpecialistStock =>
        _rounds.OrderBy(p => p.Key.Calibre).ThenBy(p => p.Key.Kind);

    public IEnumerable<KeyValuePair<string, int>> RocketStock => _rockets.OrderBy(p => p.Key, StringComparer.Ordinal);

    /// <summary>Bare airframes on offer by stock airframe id.</summary>
    public IEnumerable<KeyValuePair<int, int>> Airframes => _airframes.Where(p => p.Value > 0).OrderBy(p => p.Key);

    /// <summary>Guns on offer by calibre row, one count a barrel.</summary>
    public IEnumerable<KeyValuePair<int, int>> Guns => _guns.Where(p => p.Value > 0).OrderBy(p => p.Key);

    /// <summary>Engines on offer, every one whole.</summary>
    public IEnumerable<KeyValuePair<EngineStock, int>> Engines =>
        _engines.Where(p => p.Value > 0).OrderBy(p => p.Key.Size).ThenBy(p => p.Key.Id);

    /// <summary>The catalogue price of one lot of <paramref name="line"/>.</summary>
    public static int LotPrice(AmmoLine line, CareerTunes tunes) =>
        tunes.RoundPricePer100[Math.Clamp(line.Calibre, 0, tunes.RoundPricePer100.Count - 1)] * tunes.KindPriceFactor[line.Kind];

    /// <summary>The catalogue value of <paramref name="rounds"/> rounds of <paramref name="line"/>; slug, never sold, has none.</summary>
    public static double RoundsValue(AmmoLine line, int rounds, CareerTunes tunes) =>
        tunes.KindPriceFactor.ContainsKey(line.Kind) ? (double)rounds * LotPrice(line, tunes) / RoundsPerLot : 0;

    /// <summary>Lots of <paramref name="line"/> on the shelf; slug, never stocked, answers 0.</summary>
    public int LotsOf(AmmoLine line) => Hold.CountOf(_rounds, line) / RoundsPerLot;

    public int RocketsOf(string weaponId) => Hold.CountOf(_rockets, weaponId);

    public int AirframesOf(int airframe) => Hold.CountOf(_airframes, airframe);

    public int GunsOf(int calibre) => Hold.CountOf(_guns, calibre);

    public int EnginesOf(EngineStock engine) => Hold.CountOf(_engines, engine.As(false));

    /// <summary>Rolls the week's stock, replacing what was left. Pure in the seed and the week. Every count
    /// rolled is then times <paramref name="stock"/>, the owner's standing factor, so the draws never move.</summary>
    public void Restock(ulong careerSeed, int week, CareerTunes tunes, double stock = 1.0)
    {
        _rounds.Clear();
        _rockets.Clear();
        var dice = CareerDice.For(careerSeed, "shelf", week);
        int draw = 0;
        int maxLots = tunes.MaxSpecialistRounds / RoundsPerLot;
        for (int calibre = 0; calibre < tunes.RoundPricePer100.Count; calibre++)
        {
            foreach (var kind in SpecialistKinds)
            {
                int lots = dice.Range(draw++, 0, maxLots);
                if (lots > 0)
                {
                    _rounds[new AmmoLine(calibre, kind)] = lots * RoundsPerLot;
                }
            }
        }

        foreach (string id in tunes.RocketPrices.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            int count = dice.Range(draw++, 0, tunes.MaxRocketsPerId);
            if (count > 0)
            {
                _rockets[id] = count;
            }
        }

        Scale(_rounds, stock, RoundsPerLot);
        Scale(_rockets, stock, 1);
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
        for (int i = 0; i < tunes.MarketAirframes; i++)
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
            Hold.Add(_guns, calibre, dice.Range(draw++, 0, tunes.MaxMarketGuns));
        }

        for (int i = 0; i < tunes.MarketEngines; i++)
        {
            int size = dice.Range(draw++, 0, EngineStock.Sizes - 1);
            Hold.Add(_engines, new EngineStock(size, dice.Range(draw++, 0, HangarEconomy.EngineCostOffsets.Length - 1)), 1);
        }

        Scale(_airframes, stock, 1);
        Scale(_guns, stock, 1);
        Scale(_engines, stock, 1);
    }

    /// <summary>Takes <paramref name="lots"/> lots off the shelf; false, changing nothing, when it lacks them.</summary>
    public bool TakeRounds(AmmoLine line, int lots) => TakeAll(_rounds, line, lots * RoundsPerLot, lots);

    public bool TakeRockets(string weaponId, int count) => TakeAll(_rockets, weaponId, count, count);

    public bool TakeAirframe(int airframe) => TakeAll(_airframes, airframe, 1, 1);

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

    /// <summary>Restores a saved market exactly.</summary>
    internal void RestoreMarket(IEnumerable<KeyValuePair<int, int>> airframes, IEnumerable<KeyValuePair<int, int>> guns, IEnumerable<KeyValuePair<EngineStock, int>> engines)
    {
        _airframes.Clear();
        _guns.Clear();
        _engines.Clear();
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

    // Every count times factor in whole units of `unit`, rounded half up; a factor of 1 leaves the roll exact.
    private static void Scale<T>(Dictionary<T, int> stock, double factor, int unit)
        where T : notnull
    {
        foreach (var key in stock.Keys.ToList())
        {
            stock[key] = (int)Math.Round(stock[key] / unit * factor, MidpointRounding.AwayFromZero) * unit;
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
