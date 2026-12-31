using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;

namespace CSVM.Session.Career;

/// <summary>What one crate of cargo holds; <see cref="MarketTunes.CrateBasePrices"/> prices each.
/// A save names a kind, so a new kind is appended and a kind is never renamed.</summary>
public enum GoodsKind
{
    Fuel,
    Munitions,
    MachineParts,
    Liquor,
    Medicine,
    Valuables,
    Grain,
    Cattle,
    Helium,
    Coal,
}

/// <summary>What a captured prize is. Both carry crates; only a transport rolls the fitted-plane
/// find, and only a zeppelin is sold or ransomed whole.</summary>
public enum PrizeKind
{
    Transport,
    Zeppelin,
}

/// <summary>A captured zeppelin waiting for the captain's call, by its world node, and what it sells
/// for: <see cref="MarketTunes.ZeppelinPrizePerThreat"/> times the contract's skulls. <c>Name</c> is the ship's, null in a save
/// without one, and <c>Owner</c> the target faction's id.</summary>
public sealed record ZeppelinPrize(string Node, int Price, string? Name = null, string? Owner = null)
{
    /// <summary>What the pages call it: its name, else its node.</summary>
    public string Title => Name ?? Node;

    /// <summary>Whether the gang may keep it: a class with a hangar deck, never an original mission hull.</summary>
    public bool CanKeep => Zeppelin.ClassesForSale.Contains(Node);

    /// <summary>What its owner pays to have it back, <see cref="MarketTunes.ZeppelinRansomShare"/> of the price.</summary>
    public int Ransom(CareerTunes tunes) => (int)Math.Round(Price * tunes.Market.ZeppelinRansomShare, MidpointRounding.AwayFromZero);
}

/// <summary>What <see cref="CareerState.CompleteSortie"/> did with a sortie's capture: the crates
/// stowed, those sold at once and their cash. <c>Found</c> holds each plane found, joined or
/// waiting in <see cref="Spoils.FoundPlanes"/>.</summary>
public sealed record PrizeOutcome(IReadOnlyDictionary<GoodsKind, int> Stowed, IReadOnlyDictionary<GoodsKind, int> SoldAtOnce,
    int SoldAtOnceCash, IReadOnlyList<PlaneInstance> Found);

/// <summary>
/// The cargo's prices and the fitted-plane find. A crate sells at any port at its base price times
/// the port's factor. That is <see cref="MarketTunes.CargoDearFactor"/> for the kinds the port wants,
/// <see cref="MarketTunes.CargoCheapFactor"/> for the kinds it has plenty of, and 1 for the rest.
/// The find is pure in the career's seed, the day and the prize's index on its own dice stream.
/// </summary>
public static class Cargo
{
    /// <summary>One crate of <paramref name="kind"/> at its base price.</summary>
    public static int BasePrice(GoodsKind kind, CareerTunes tunes) => tunes.Market.CrateBasePrices.TryGetValue(kind, out int price) ? price : 0;

    /// <summary>The factor <paramref name="port"/> pays on <paramref name="kind"/>'s base price.</summary>
    public static double PortFactor(GoodsKind kind, Port port, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(port);
        return port.Dear?.Contains(kind) == true ? tunes.Market.CargoDearFactor
            : port.Cheap?.Contains(kind) == true ? tunes.Market.CargoCheapFactor
            : 1.0;
    }

    /// <summary>One crate of <paramref name="kind"/> at <paramref name="port"/>, before the quartermaster.</summary>
    public static int PortPrice(GoodsKind kind, Port port, CareerTunes tunes) =>
        (int)Math.Round(BasePrice(kind, tunes) * PortFactor(kind, port, tunes), MidpointRounding.AwayFromZero);

    /// <summary>One crate sold at once at the debrief, the hold full: <see cref="MarketTunes.CrateAtOnceShare"/> of the base.</summary>
    public static int AtOncePrice(GoodsKind kind, CareerTunes tunes) =>
        (int)Math.Round(BasePrice(kind, tunes) * tunes.Market.CrateAtOnceShare, MidpointRounding.AwayFromZero);

    /// <summary>The stock airframe captured transport <paramref name="prize"/> carries as a fitted
    /// plane, or null, at <see cref="MarketTunes.FittedPlaneChance"/>. The airframe is drawn as the
    /// generator draws an enemy's, by the decoded availability column.</summary>
    public static int? FoundAirframe(ulong seed, int day, int prize, CareerTunes tunes)
    {
        var dice = CareerDice.For(seed, "plane-find", day, prize);
        if (dice.Unit(0) >= tunes.Market.FittedPlaneChance)
        {
            return null;
        }

        // ponytail: weighted by the availability column, so the latest unlocks are found most; enemies left it (living-sky decision 15).
        int total = HangarEconomy.Airframes.Sum(a => Math.Max(1, a.Availability));
        int pick = dice.Range(1, 0, total - 1);
        for (int id = 0; id < HangarEconomy.Airframes.Length; id++)
        {
            pick -= Math.Max(1, HangarEconomy.Airframes[id].Availability);
            if (pick < 0)
            {
                return id;
            }
        }

        return HangarEconomy.Airframes.Length - 1;
    }
}
