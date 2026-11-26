using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;

namespace CSVM.Session.Career;

/// <summary>The four gun ammunition kinds, the vocabulary of <c>docs/formats/loadouts.md</c>.</summary>
public enum AmmoKind
{
    Slug,
    DumDum,
    ArmourPiercing,
    Magnesium,
}

/// <summary>One stock line of gun ammunition: a calibre id (0 for .30 through 4 for .70) and a kind.</summary>
public readonly record struct AmmoLine(int Calibre, AmmoKind Kind)
{
    /// <summary>The line a gun weapon id fires: <c>wep_30</c> to <c>wep_73</c> hold each calibre's
    /// four kinds as consecutive ids (<c>docs/formats/loadouts.md</c>). Null for any other id.</summary>
    public static AmmoLine? OfWeapon(string weaponId)
    {
        if (!weaponId.StartsWith("wep_", StringComparison.Ordinal)
            || !int.TryParse(weaponId.AsSpan(4), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n)
            || n < 30 || n > 73 || n % 10 > 3)
        {
            return null;
        }

        return new AmmoLine((n / 10) - 3, (AmmoKind)(n % 10));
    }
}

/// <summary>Loose guns of one calibre row (0 for .30 through 4 for .70), whole or damaged. One
/// count is one barrel, so a twin mount is two; the calibre is <see cref="GunChoice.Calibre"/>'s.</summary>
public readonly record struct GunStock(int Calibre, bool Damaged = false)
{
    /// <summary>One barrel's catalogue price, the gun table's wing column: a turret's dearer column
    /// prices the mount as well as the gun.</summary>
    public int CataloguePrice => HangarEconomy.GunTable[Calibre].WingCost;

    /// <summary>The same guns whole or damaged.</summary>
    public GunStock As(bool damaged) => this with { Damaged = damaged };
}

/// <summary>Loose engines of one <see cref="CustomPlaneDef.Engine"/> id (0 to 5) and one size,
/// whole or damaged. The catalogue prices an engine by its airframe's engine base, which takes
/// three values. An engine of one size fits every airframe of that size and no other.</summary>
public readonly record struct EngineStock(int Size, int Id, bool Damaged = false)
{
    // The engine bases' costs, smallest first: one per engine size.
    private static readonly int[] SizeCosts = HangarEconomy.EngineBases.Select(b => b.Cost).Distinct().Order().ToArray();

    /// <summary>How many engine sizes the airframes take.</summary>
    public static int Sizes => SizeCosts.Length;

    /// <summary>The catalogue price: the size's base plus the id's offset, as the hangar prices it.</summary>
    public int CataloguePrice => SizeCosts[Size] + HangarEconomy.EngineCostOffsets[Id];

    /// <summary>The engine <paramref name="engineId"/> as fitted to <paramref name="airframe"/>.</summary>
    public static EngineStock Of(int airframe, int engineId, bool damaged = false) =>
        new(SizeOf(airframe), engineId, damaged);

    /// <summary>The engine size <paramref name="airframe"/> takes.</summary>
    public static int SizeOf(int airframe) => Array.IndexOf(SizeCosts, HangarEconomy.EngineBases[airframe].Cost);

    /// <summary>Whether this engine fits <paramref name="airframe"/>.</summary>
    public bool Fits(int airframe) => SizeOf(airframe) == Size;

    /// <summary>The same engines whole or damaged.</summary>
    public EngineStock As(bool damaged) => this with { Damaged = damaged };
}

/// <summary>
/// The zeppelin's hold: gun rounds counted per calibre and kind, rockets per <c>wep_*</c> id, and
/// loose guns and engines. A damaged part counts apart from a whole one. A flight check
/// loads ammunition from it and a debrief returns what was not fired, so ammunition is paid for
/// once, when it is bought. Planes are not hold stock: a bought airframe joins the gang's planes.
/// Of the rockets, guns and engines, a salvaged share carries the salvage mark, which a broker pays
/// more for. A take spends the unmarked first unless asked otherwise, so a part fitted and taken off
/// again comes back unmarked.
/// </summary>
public sealed class Hold
{
    private readonly Dictionary<AmmoLine, int> _rounds = new();
    private readonly Dictionary<string, int> _rockets = new(StringComparer.Ordinal);
    private readonly Dictionary<GunStock, int> _guns = new();
    private readonly Dictionary<EngineStock, int> _engines = new();

    // The salvage-marked share of each count above, never more than it.
    private readonly Dictionary<string, int> _salvagedRockets = new(StringComparer.Ordinal);
    private readonly Dictionary<GunStock, int> _salvagedGuns = new();
    private readonly Dictionary<EngineStock, int> _salvagedEngines = new();

    public IEnumerable<KeyValuePair<AmmoLine, int>> Rounds =>
        _rounds.Where(p => p.Value > 0).OrderBy(p => p.Key.Calibre).ThenBy(p => p.Key.Kind);

    public IEnumerable<KeyValuePair<string, int>> Rockets =>
        _rockets.Where(p => p.Value > 0).OrderBy(p => p.Key, StringComparer.Ordinal);

    public IEnumerable<KeyValuePair<GunStock, int>> Guns =>
        _guns.Where(p => p.Value > 0).OrderBy(p => p.Key.Calibre).ThenBy(p => p.Key.Damaged);

    public IEnumerable<KeyValuePair<EngineStock, int>> Engines =>
        _engines.Where(p => p.Value > 0).OrderBy(p => p.Key.Size).ThenBy(p => p.Key.Id).ThenBy(p => p.Key.Damaged);

    public IEnumerable<KeyValuePair<string, int>> SalvagedRockets =>
        _salvagedRockets.Where(p => p.Value > 0).OrderBy(p => p.Key, StringComparer.Ordinal);

    public IEnumerable<KeyValuePair<GunStock, int>> SalvagedGuns =>
        _salvagedGuns.Where(p => p.Value > 0).OrderBy(p => p.Key.Calibre).ThenBy(p => p.Key.Damaged);

    public IEnumerable<KeyValuePair<EngineStock, int>> SalvagedEngines =>
        _salvagedEngines.Where(p => p.Value > 0).OrderBy(p => p.Key.Size).ThenBy(p => p.Key.Id).ThenBy(p => p.Key.Damaged);

    public int RoundsOf(AmmoLine line) => CountOf(_rounds, line);

    /// <summary>Every rocket of the id, marked or not; so for guns and engines.</summary>
    public int RocketsOf(string weaponId) => CountOf(_rockets, weaponId);

    public int GunsOf(GunStock guns) => CountOf(_guns, guns);

    public int EnginesOf(EngineStock engines) => CountOf(_engines, engines);

    /// <summary>How many of <see cref="RocketsOf"/> carry the salvage mark; so for guns and engines.</summary>
    public int SalvagedRocketsOf(string weaponId) => CountOf(_salvagedRockets, weaponId);

    public int SalvagedGunsOf(GunStock guns) => CountOf(_salvagedGuns, guns);

    public int SalvagedEnginesOf(EngineStock engines) => CountOf(_salvagedEngines, engines);

    public void AddRounds(AmmoLine line, int count) => Add(_rounds, line, count);

    /// <summary>Adds rockets, salvage-marked when <paramref name="salvaged"/>; so for guns and engines.</summary>
    public void AddRockets(string weaponId, int count, bool salvaged = false) => Add(_rockets, _salvagedRockets, weaponId, count, salvaged);

    public void AddGuns(GunStock guns, int count, bool salvaged = false) => Add(_guns, _salvagedGuns, guns, count, salvaged);

    public void AddEngines(EngineStock engines, int count, bool salvaged = false) => Add(_engines, _salvagedEngines, engines, count, salvaged);

    /// <summary>Puts a gun taken off a plane, or salvaged, into the hold: a twin mount is two
    /// barrels. An empty slot adds nothing.</summary>
    public void AddGun(GunChoice gun, bool damaged, bool salvaged = false)
    {
        if (gun.Calibre is { } calibre)
        {
            AddGuns(new GunStock(calibre, damaged), gun.Twin ? 2 : 1, salvaged);
        }
    }

    /// <summary>Takes up to <paramref name="count"/> rounds and answers how many it took.</summary>
    public int TakeRounds(AmmoLine line, int count) => Take(_rounds, line, count);

    /// <summary>Takes up to <paramref name="count"/> rockets and answers how many it took: the
    /// unmarked first, or the salvage-marked first when <paramref name="salvagedFirst"/>.</summary>
    public int TakeRockets(string weaponId, int count, bool salvagedFirst = false) => Take(_rockets, _salvagedRockets, weaponId, count, salvagedFirst);

    /// <summary>Takes up to <paramref name="count"/> guns, as <see cref="TakeRockets"/> does.</summary>
    public int TakeGuns(GunStock guns, int count, bool salvagedFirst = false) => Take(_guns, _salvagedGuns, guns, count, salvagedFirst);

    /// <summary>Takes up to <paramref name="count"/> engines, as <see cref="TakeRockets"/> does.</summary>
    public int TakeEngines(EngineStock engines, int count, bool salvagedFirst = false) => Take(_engines, _salvagedEngines, engines, count, salvagedFirst);

    /// <summary>The count of <paramref name="key"/>, zero when absent; the shelf's stock reads the same way.</summary>
    internal static int CountOf<T>(Dictionary<T, int> stock, T key)
        where T : notnull => stock.TryGetValue(key, out int n) ? n : 0;

    internal static void Add<T>(Dictionary<T, int> stock, T key, int count)
        where T : notnull => stock[key] = CountOf(stock, key) + Positive(count);

    internal static int Take<T>(Dictionary<T, int> stock, T key, int count)
        where T : notnull
    {
        int taken = Math.Min(CountOf(stock, key), Positive(count));
        stock[key] = CountOf(stock, key) - taken;
        return taken;
    }

    /// <summary>Restores a saved hold's salvage marks over the counts already read, each capped at its count.</summary>
    internal void RestoreSalvaged(IEnumerable<KeyValuePair<string, int>> rockets, IEnumerable<KeyValuePair<GunStock, int>> guns, IEnumerable<KeyValuePair<EngineStock, int>> engines)
    {
        Mark(_rockets, _salvagedRockets, rockets);
        Mark(_guns, _salvagedGuns, guns);
        Mark(_engines, _salvagedEngines, engines);
    }

    private static void Add<T>(Dictionary<T, int> stock, Dictionary<T, int> salvaged, T key, int count, bool marked)
        where T : notnull
    {
        Add(stock, key, count);
        if (marked)
        {
            Add(salvaged, key, count);
        }
    }

    // The marked share is taken first only when asked, then capped at what is left, so an unmarked
    // take spends the unmarked before any mark.
    private static int Take<T>(Dictionary<T, int> stock, Dictionary<T, int> salvaged, T key, int count, bool salvagedFirst)
        where T : notnull
    {
        if (salvagedFirst)
        {
            Take(salvaged, key, count);
        }

        int taken = Take(stock, key, count);
        salvaged[key] = Math.Min(CountOf(salvaged, key), CountOf(stock, key));
        return taken;
    }

    private static void Mark<T>(Dictionary<T, int> stock, Dictionary<T, int> salvaged, IEnumerable<KeyValuePair<T, int>> marks)
        where T : notnull
    {
        foreach (var (key, n) in marks)
        {
            salvaged[key] = Math.Min(Positive(n), CountOf(stock, key));
        }
    }

    private static int Positive(int count) =>
        count >= 0 ? count : throw new ArgumentOutOfRangeException(nameof(count), "a stock count is never negative");
}
