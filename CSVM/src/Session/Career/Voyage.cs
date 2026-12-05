using System;
using System.Collections.Generic;
using System.Linq;
using HeatRules = CSVM.Session.Career.Heat;

namespace CSVM.Session.Career;

/// <summary>
/// The gang's ports and its travel between them, owned by <see cref="CareerState"/> as <c>Voyage</c>. It keeps
/// every port's state and the mooring, so the shelf, recruits and board it answers are the moored port's. It
/// quotes and refuses a trip, rolls its ambush and moors. The hub's <see cref="CareerState.Travel"/> drives
/// these steps in its own order, since a trip passes days through the hub's day loop.
/// </summary>
public sealed class Voyage
{
    private readonly CareerState _career;
    private readonly List<PortState> _ports;
    private PortState _moored;

    internal Voyage(CareerState career, ulong seed)
    {
        _career = career;
        _ports = CareerPorts.All.Select(p => new PortState(p, seed)).ToList();
        _moored = _ports[0];
    }

    /// <summary>The port the zeppelin is moored at; a new career starts at <see cref="CareerPorts.Start"/>.</summary>
    public Port Moored => _moored.Port;

    /// <summary>Every port's remembered shelf, pool and board, in <see cref="CareerPorts.All"/>'s order.</summary>
    public IReadOnlyList<PortState> Ports => _ports;

    /// <summary>The moored port's shelf.</summary>
    public PortShelf Shelf => _moored.Shelf;

    /// <summary>This week's candidates for hire at the moored port; none while a <see cref="Held"/> trip is between ports.</summary>
    public RecruitPool Recruits => Held == null ? _moored.Recruits : new();

    /// <summary>The moored port's board; an empty one while a <see cref="Held"/> trip is between ports.</summary>
    public ContractBoard Board => Held == null ? _moored.Board : new();

    /// <summary>The trip its raiders hold part way (#501): its port of departure and the trip as taken. Its fuel, days and
    /// mooring were settled at departure, so <see cref="CareerState.ContinueTravel"/> only lands it. Null while moored.</summary>
    public (Port From, Trip Trip)? Held { get; internal set; }

    /// <summary>The departure day of the last trip raiders ambushed, null before any. No raiders roll within
    /// <see cref="CareerTunes.AmbushCooldownDays"/> of it; the law's hunters neither wait for it nor set it.</summary>
    public int? LastAmbushDay { get; internal set; }

    /// <summary>The pirate gangs whose standing is at or below <see cref="CareerTunes.AmbushHostileTier"/>, each adding its share to a trip's raiders.</summary>
    public int HostileGangs => Factions.Shipped.All.Count(f => f.Kind == FactionKind.PirateGang && _career.Standing.TierOf(f.Id, _career.Tunes) <= _career.Tunes.AmbushHostileTier);

    /// <summary>The remembered state of the port with <paramref name="portId"/>, or null.</summary>
    public PortState? PortAt(string portId) => _ports.Find(p => p.Port.Id == portId);

    /// <summary>The trip's days and fuel to <paramref name="portId"/>, and why <see cref="CareerState.Travel"/> refuses
    /// it, or null; a port whose owner's standing is below <see cref="CareerTunes.MooringRefusedBelow"/> refuses. So does one out of a running Legends act's region. Days are <see cref="CareerTravel.BaseDays"/> times the zeppelin's and navigator's
    /// factors, rounded, at least one. Fuel is the tunes' per day times the engines' factor.</summary>
    public Trip TripQuote(string portId)
    {
        var c = _career;
        var to = CareerPorts.Of(portId);
        if (to == null || to == Moored)
        {
            return new Trip(0, 0, to == null ? "Unknown port" : "Already moored here");
        }

        double days = CareerTravel.BaseDays(CareerTravel.Km(Moored, to), c.Tunes) * c.Zeppelin.TravelDaysFactor * c.Hands.NavigatorDaysFactor;
        var trip = new Trip(Math.Max(1, (int)Math.Round(days, MidpointRounding.AwayFromZero)), 0, null);
        trip = trip with { Fuel = (int)Math.Round(trip.Days * c.Tunes.FuelPerDay * c.Zeppelin.FuelPerDayFactor, MidpointRounding.AwayFromZero) };
        return trip with
        {
            Refusal = c.Finished ? "The career is over"
                : c.Jobs.PendingDefence != null ? "Raiders are closing in"
                : Held != null ? "The zeppelin is under way"
                : c.Jobs.PendingEvent != null ? "An event waits for an answer"
                : c.Jobs.ActiveContract != null ? "Fly the contract or abandon it first"
                : c.Legends.Running is { } act && to.Region != act.Act.Region ? "The act keeps the zeppelin in " + act.Act.Region
                : c.Zeppelin.InYard ? "The shipyard is at work"
                : !to.Lawless && c.Standing.Of(to.Nation) < c.Tunes.MooringRefusedBelow ? (Factions.Shipped.Of(to.Nation)?.Name ?? to.Nation) + " refuses the zeppelin a mooring"
                : c.Notoriety.PortsClosed && HeatRules.Lawful(to, Factions.Shipped) ? "The law has closed the port"
                : !c.Ledger.CanAfford(trip.Fuel) ? "Not enough cash for fuel"
                : null,
        };
    }

    /// <summary>Moors the zeppelin at <paramref name="portId"/> at once, the calendar unmoved: the
    /// store's and travel's seam. False for an unknown port.</summary>
    internal bool MoorAt(string portId)
    {
        if (PortAt(portId) is not { } port)
        {
            return false;
        }

        _moored = port;
        return true;
    }

    /// <summary>Whether a trip to <paramref name="to"/> leaving today is ambushed. Out of the cooldown, raiders roll at the
    /// destination's threat floor and the hostile gangs' shares, less the navigator's cut, plus <paramref name="rise"/>.
    /// A trip into the hunted region also rolls the law's hunters.</summary>
    internal bool Ambushes(Port to, double rise)
    {
        var c = _career;
        bool raiders = !(LastAmbushDay is { } last && c.Day - last < c.Tunes.AmbushCooldownDays)
            && CareerTravel.Ambushed(c.Seed, c.Day, to, CareerTravel.AmbushChance(c.Tunes.ThreatFloorOf(to.Region), c.Hands.NavigatorAmbushCut, c.Tunes, HostileGangs) + rise);
        LastAmbushDay = raiders ? c.Day : LastAmbushDay;
        return raiders || (to.Region == c.Notoriety.HuntedRegion && HeatRules.Hunted(c.Seed, c.Day, to, c.Tunes));
    }
}
