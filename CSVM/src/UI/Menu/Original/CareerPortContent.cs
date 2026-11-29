using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's port shows on its ammunition, market and sale pages, pure over the career's state.
/// That is the shelf's lines and prices, the market's and the sale's table rows with their refusals and
/// actions, and the port's lines. The sale's prize rows are <see cref="CareerPrizesContent"/>'s; the port
/// page, <see cref="CareerPortPage"/>, lays them out.
/// </summary>
internal static class CareerPortContent
{
    /// <summary>The rounds the ammunition page lists down the left page, and the market's and the sale's window.</summary>
    internal const int ListedShelf = 16;

    // The rockets the ammunition page lists down the right page.
    private const int ListedRockets = 9;

    /// <summary>What the port offers this gang: the week's specialist rounds in the calibres its planes
    /// mount, then the week's rockets. Each list is capped to its page.</summary>
    public static List<(AmmoLine? Rounds, string? Rocket)> ShelfLines(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var calibres = state.Planes.SelectMany(p => p.Build.Guns).Select(g => g.Calibre).OfType<int>().ToHashSet();
        var rounds = state.Voyage.Shelf.SpecialistStock.Where(p => p.Value >= PortShelf.RoundsPerLot && calibres.Contains(p.Key.Calibre)).Select(p => p.Key)
            .OrderBy(l => l.Calibre).ThenBy(l => l.Kind)
            .Select(l => ((AmmoLine?)l, (string?)null));
        var rockets = state.Voyage.Shelf.RocketStock.Where(p => p.Value > 0).Select(p => ((AmmoLine?)null, (string?)p.Key));
        return rounds.Take(ListedShelf).Concat(rockets.Take(ListedRockets)).ToList();
    }

    /// <summary>A shelf line's price: a lot of rounds, or a rocket.</summary>
    public static int Price(CareerState state, (AmmoLine? Rounds, string? Rocket) item) =>
        state.Market.BuyPrice(item.Rounds is { } line ? PortShelf.LotPrice(line, state.Tunes) : state.Tunes.RocketPrice(item.Rocket!));

    /// <summary>A shelf line's cells: the lots or rockets left, the name and the price.</summary>
    public static string ShelfText(CareerFeature career, CareerState state, (AmmoLine? Rounds, string? Rocket) item) => item.Rounds is { } line
        ? Cells(state.Voyage.Shelf.LotsOf(line), RoundsName(career, line), Price(state, item))
        : Cells(state.Voyage.Shelf.RocketsOf(item.Rocket!), career.RocketLabel(item.Rocket!), Price(state, item));

    /// <summary>A press on a shelf line: one lot of its rounds, or one rocket.</summary>
    public static bool Buy(CareerFeature career, (AmmoLine? Rounds, string? Rocket) item) =>
        item.Rounds is { } line ? career.BuyRounds(line, 1) : career.BuyRockets(item.Rocket!, 1);

    /// <summary>The port's line under the page plaque: its name, region and whether it has a shipyard.</summary>
    public static string PortLine(CareerState state)
    {
        var moored = state.Voyage.Moored;
        return string.Format(CultureInfo.InvariantCulture, "{0}, {1}: {2}", moored.Name, Words(moored.Region), moored.Shipyard ? "a shipyard" : "no shipyard");
    }

    /// <summary>The broker's line under the port's while one is in port, else null.</summary>
    public static string? BrokerLine(CareerState state) => state.Market.BrokerInPort
        ? string.Format(CultureInfo.InvariantCulture, "Broker in port: {0:P0} for salvaged parts.", state.Tunes.BrokerSellRate)
        : null;

    /// <summary>The sale page's line under its heading: what the port pays, and the broker's rate while one is in port.</summary>
    public static string SalePays(CareerState state) =>
        string.Format(CultureInfo.InvariantCulture, "The port pays {0:P0} of the price, less when damaged.", state.Tunes.SellRate)
        + (state.Market.BrokerInPort ? string.Format(CultureInfo.InvariantCulture, " Broker in port: {0:P0} for salvaged parts.", state.Tunes.BrokerSellRate) : string.Empty);

    /// <summary>The logbook Market tab's table, BUY's or <paramref name="sell"/>'s: each row's port page key, cells and
    /// refusal. BUY is the shelf's rounds and rockets, then the market's guns and engines; SELL the hold's crates, then its
    /// parts, rounds and rockets. Airframes, the gang's planes and the prizes are the Aircraft and Zeppelin tabs', and the
    /// brig the Crew tab's. A trade row's key is its <see cref="TradeLines"/> index with no found plane asking.</summary>
    public static List<(string Key, string Text, string? Why)> MarketLines(CareerFeature career, CareerState state, bool sell)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        var lines = new List<(string Key, string Text, string? Why)>();
        var shelf = sell ? new List<(AmmoLine? Rounds, string? Rocket)>() : ShelfLines(state);
        for (int i = 0; i < shelf.Count; i++)
        {
            lines.Add((CareerPortPage.ShelfRowPrefix + i.ToString(CultureInfo.InvariantCulture), ShelfText(career, state, shelf[i]), Short(state, Price(state, shelf[i]))));
        }

        // The sale's prize rows run two a found plane, two a zeppelin, two a crate kind, three a captive, then the planes.
        var spoils = state.Spoils;
        int crates = 2 * (spoils.FoundPlanes.Count + spoils.ZeppelinPrizes.Count);
        int cratesEnd = CareerPrizesContent.CaptiveTop(state);
        int hold = cratesEnd + (3 * spoils.Captives.Count) + state.Planes.Count;
        int airframes = state.Voyage.Shelf.Airframes.Count() + state.Voyage.Shelf.Used.Count;
        var trade = TradeLines(career, state, !sell, null, _ => { });
        for (int i = 0; i < trade.Count; i++)
        {
            if (sell ? (i >= crates && i < cratesEnd) || i >= hold : i >= airframes)
            {
                lines.Add((CareerPortPage.TradeRowPrefix + i.ToString(CultureInfo.InvariantCulture), trade[i].Text, trade[i].Why));
            }
        }

        return lines;
    }

    /// <summary>The logbook Aircraft tab's table, BUY's or <paramref name="sell"/>'s. BUY is the shelf's new airframes, then its used
    /// offers, each the plane it sells as. SELL is the found planes marked PRIZE, then the gang's planes. Each line keeps its
    /// <see cref="TradeLines"/> key and refusal, a found plane's SELL IT and KEEP IT both, with no found plane asking.</summary>
    public static List<AircraftLine> AircraftLines(CareerFeature career, CareerState state, bool sell)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        var lines = new List<AircraftLine>();
        var trade = TradeLines(career, state, !sell, null, _ => { });
        if (!sell)
        {
            foreach (var (airframe, n) in state.Voyage.Shelf.Airframes)
            {
                var fit = career.StockFit(airframe);
                lines.Add(new(Key(lines.Count), null, Cells(n, career.AirframeLabel(airframe), state.Market.PlaneBuyPrice(airframe, fit)), trade[lines.Count].Why,
                    new PlaneInstance(CareerState.Starter(airframe, 0, fit))));
            }

            for (int i = 0; i < state.Voyage.Shelf.Used.Count; i++)
            {
                var (plane, price) = Used(career, state, i);
                lines.Add(new(Key(lines.Count), null, Cells(1, career.AirframeLabel(plane.Build.Airframe) + ", used", price), trade[lines.Count].Why, plane, Used: true));
            }

            return lines;
        }

        // The sale's prize rows lead it, two a found plane (SELL IT, KEEP IT); the gang's planes follow them all.
        var found = state.Spoils.FoundPlanes;
        for (int i = 0; i < found.Count; i++)
        {
            lines.Add(new(Key(2 * i), Key((2 * i) + 1), "PRIZE" + Cells(null, found[i].Build.Name, state.Spoils.FoundPlaneSalePrice(i)), trade[2 * i].Why, found[i]));
        }

        int planes = CareerPrizesContent.Lines(career, state, null, _ => { }).Count;
        for (int i = 0; i < state.Planes.Count; i++)
        {
            lines.Add(new(Key(planes + i), null, trade[planes + i].Text, trade[planes + i].Why, state.Planes[i]));
        }

        return lines;

        static string Key(int i) => CareerPortPage.TradeRowPrefix + i.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The market page's or the sale page's table rows, each with why it is refused (null when live) and
    /// what a press does. A buy is refused when cash does not cover it, and an airframe with the deck full; a
    /// plane's sale while no other could fly. A row leads with what is left or held. The sale page's prize rows
    /// lead it, the found plane <paramref name="keeping"/> asks about turning them into the planes to sell.</summary>
    public static List<(string Text, string? Why, Func<bool> Act)> TradeLines(CareerFeature career, CareerState state, bool market, int? keeping, Action<int?> ask)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        var lines = new List<(string Text, string? Why, Func<bool> Act)>();
        if (market)
        {
            foreach (var (airframe, n) in state.Voyage.Shelf.Airframes)
            {
                int price = state.Market.PlaneBuyPrice(airframe, career.StockFit(airframe));
                lines.Add((Cells(n, career.AirframeLabel(airframe) + " airframe", price), state.HangarFull ? DeckFull : Short(state, price),
                    () => career.BuyAirframe(airframe)));
            }

            for (int i = 0; i < state.Voyage.Shelf.Used.Count; i++)
            {
                int index = i;
                var (plane, price) = Used(career, state, i);
                lines.Add((Cells(1, career.AirframeLabel(plane.Build.Airframe) + " airframe, used", price), state.HangarFull ? DeckFull : Short(state, price),
                    () => career.BuyUsedPlane(index)));
            }

            foreach (var (calibre, n) in state.Voyage.Shelf.Guns)
            {
                int price = state.Market.BuyPrice(new GunStock(calibre).CataloguePrice);
                lines.Add((Cells(n, GunName(new GunStock(calibre)), price), Short(state, price), () => career.BuyGuns(calibre, 1)));
            }

            foreach (var (engine, n) in state.Voyage.Shelf.Engines)
            {
                int price = state.Market.BuyPrice(engine.CataloguePrice);
                lines.Add((Cells(n, EngineName(engine), price), Short(state, price), () => career.BuyEngine(engine)));
            }
        }
        else
        {
            lines.AddRange(CareerPrizesContent.Lines(career, state, keeping, ask).Select(p => (p.Text, p.Why, p.Act)));
            if (keeping != null)
            {
                return lines;
            }

            for (int i = 0; i < state.Planes.Count; i++)
            {
                int index = i;
                lines.Add((Cells(null, state.Planes[i].Build.Name, state.Market.PlaneSalePrice(i)), state.Market.CanSellPlane(i) ? null : NoFlier, () => career.SellPlane(index)));
            }

            foreach (var (guns, n) in state.Hold.Guns)
            {
                Sale(n, state.Hold.SalvagedGunsOf(guns), GunName(guns), guns.CataloguePrice, guns.Damaged, () => career.SellGuns(guns, 1));
            }

            foreach (var (engine, n) in state.Hold.Engines)
            {
                Sale(n, state.Hold.SalvagedEnginesOf(engine), EngineName(engine), engine.CataloguePrice, engine.Damaged, () => career.SellEngine(engine));
            }

            foreach (var (line, n) in state.Hold.Rounds.Where(p => p.Key.Kind != AmmoKind.Slug && p.Value >= PortShelf.RoundsPerLot))
            {
                lines.Add((Cells(n / PortShelf.RoundsPerLot, RoundsName(career, line) + " lot", state.Market.SellPrice(PortShelf.LotPrice(line, state.Tunes))), null, () => career.SellRounds(line, 1)));
            }

            foreach (var (rocket, n) in state.Hold.Rockets)
            {
                Sale(n, state.Hold.SalvagedRocketsOf(rocket), career.RocketLabel(rocket), state.Tunes.RocketPrice(rocket), false, () => career.SellRockets(rocket, 1));
            }
        }

        return lines;

        // A hold stock as a bought line and a salvaged line. A sale takes the salvaged first with a
        // broker in port and the bought first otherwise, so only the line it takes from is live.
        void Sale(int held, int marked, string name, int catalogue, bool damaged, Func<bool> act)
        {
            bool broker = state.Market.BrokerInPort;
            if (held > marked)
            {
                lines.Add((Cells(held - marked, name, state.Market.SellPrice(catalogue, damaged)), broker && marked > 0 ? "Broker: salvaged first" : null, act));
            }

            if (marked > 0)
            {
                lines.Add((Cells(marked, name + " salvaged", state.Market.SellPrice(catalogue, damaged, salvaged: true)), broker || held == marked ? null : "Bought ones sell first", act));
            }
        }
    }

    // Used offer i as it would be bought, and its price.
    private static (PlaneInstance Plane, int Price) Used(CareerFeature career, CareerState state, int i)
    {
        int airframe = state.Voyage.Shelf.Used[i].Airframe;
        var fit = career.StockFit(airframe);
        var plane = state.Market.UsedPlane(i, career.AirframeLabel(airframe), fit);
        return (plane, state.Market.UsedPlaneBuyPrice(plane, fit));
    }

    /// <summary>One line of the Aircraft tab. Key is the port page's key of its BUY or SELL, KeepKey a prize's KEEP. Text is
    /// its count, name and price cells, Why its refusal, Plane what its sheet reports on, and Used a used offer's.</summary>
    internal readonly record struct AircraftLine(string Key, string? KeepKey, string Text, string? Why, PlaneInstance Plane, bool Used = false);
}
