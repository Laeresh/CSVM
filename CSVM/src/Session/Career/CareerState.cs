using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using HeatRules = CSVM.Session.Career.Heat;

namespace CSVM.Session.Career;

/// <summary>What <see cref="CareerState.NextEvent"/> found next.</summary>
public enum CareerEventKind
{
    /// <summary>A plane leaves the work queue, its repair and refit done.</summary>
    ShopDone,

    /// <summary>The hurt captain is fit again.</summary>
    CaptainFit,

    /// <summary>Wages, upkeep and the debt fall due, and the port restocks.</summary>
    Payday,

    /// <summary>The shipyard finishes a module's upgrade or the gas cells' repair.</summary>
    UpgradeDone,

    /// <summary>Raiders who ambushed the trip attack now: the base defence comes before any day passes.</summary>
    BaseDefence,

    /// <summary>An event waits for the captain's answer (<see cref="CareerState.PendingEvent"/>) before any day passes.</summary>
    Event,
}

/// <summary>Who attacks in a pending base defence (<see cref="CareerState.PendingDefenceKind"/>). The save names it.</summary>
public enum DefenceKind
{
    /// <summary>Raiders who ambushed a trip, at the port it moored at.</summary>
    Ambush,

    /// <summary>The moneylender's collectors at the mooring, after a second missed instalment (decision 11).</summary>
    Collectors,

    /// <summary>The law's hunt at the mooring while <see cref="Notoriety.HuntOn"/>; B15 flies its navy hull and ace.</summary>
    Hunt,
}

/// <summary>The next event as days pass: its kind, the days to it and the plane it concerns, if any.</summary>
public readonly record struct CareerEvent(CareerEventKind Kind, int Days, string Plane = "");

/// <summary>
/// One career's whole state, engine-free: the calendar, the ledger, the gang's planes, the hold,
/// the zeppelin, the ports and the contract taken. Each port keeps its shelf, recruits and board. Every operation that passes time goes
/// through <see cref="AdvanceDays"/>, so paydays, restocks and board refreshes cannot be skipped.
/// Nothing in flight reads this; a sortie gets a mission spec and hands back a result.
/// </summary>
public sealed class CareerState
{
    /// <summary>The dice stream an event sortie's contract is rolled on, keyed by the day (B16).</summary>
    public const string EventSortieStream = "event-sortie";

    private readonly List<PlaneInstance> _planes = new();
    private CareerState(string name, ulong seed, Ledger ledger)
    {
        Name = name;
        Seed = seed;
        Ledger = ledger;
        Voyage = new Voyage(this, seed);
        Zeppelin = new Zeppelin(this);
        Notoriety = new Notoriety(this);
        Workshop = new Workshop(this);
        Market = new Market(this);
        Spoils = new Spoils(this);
        Hands = new Hands(this);
    }

    public string Name { get; }

    /// <summary>The seed every career draw derives from, fixed for the career's life.</summary>
    public ulong Seed { get; }

    /// <summary>Days since the career began; day 0 is the first.</summary>
    public int Day { get; private set; }

    /// <summary>The economy numbers. Not saved: a career always runs on the current tunes.</summary>
    public CareerTunes Tunes { get; private set; } = CareerTunes.Default;

    public Ledger Ledger { get; }

    public IReadOnlyList<PlaneInstance> Planes => _planes;

    /// <summary>The crew: the roster and the captain, the wages and the Articles, morale, injury and the traitors.</summary>
    public Hands Hands { get; }

    public Hold Hold { get; } = new();

    /// <summary>The ports and the mooring: each port's shelf, recruits and board, and the trip between them.</summary>
    public Voyage Voyage { get; }

    /// <summary>The port's trade: the prices, the brokers, and every purchase and sale.</summary>
    public Market Market { get; }

    /// <summary>What sorties bring home: the salvage pool, the crates, found planes, captured zeppelins and the brig.</summary>
    public Spoils Spoils { get; }

    /// <summary>The contract accepted and not yet flown, or null.</summary>
    public Contract? ActiveContract { get; private set; }

    /// <summary>The port where raiders ambushed the last trip, its base defence not yet flown; null when
    /// none. While set, no contract is accepted, travel is refused and the skip stops at it. The setter
    /// is the store's and the base defence's seam.</summary>
    public Port? PendingDefence { get; internal set; }

    /// <summary>Who attacks in <see cref="PendingDefence"/>; <see cref="DefenceKind.Ambush"/> with none pending. Each kind
    /// seeds its contract on its own stream. The setter is the store's seam.</summary>
    public DefenceKind PendingDefenceKind { get; internal set; }

    /// <summary>What of the first missed instalment stands unpaid, 0 for none (decision 11): the debt warning. A second
    /// miss while it stands sends the collectors. It clears when the warning's payment is made, the debt is cleared
    /// or the collectors are beaten. The setter is the store's seam.</summary>
    public int MissedInstalment { get; internal set; }

    /// <summary>What paying the debt warning at once costs: <see cref="MissedInstalment"/> and the penalty; 0 with none.</summary>
    public int ArrearsDue => MissedInstalment > 0 ? MissedInstalment + Tunes.ArrearsPenalty : 0;

    /// <summary>Whether the career is over: the collectors won with the hull down (decision 4). The save stays, read as
    /// finished; every action that passes time, spends, hires or takes a contract is refused. The setter is the store's seam.</summary>
    public bool Finished { get; internal set; }

    // Events between sorties; the table and the draw are CareerEvents'.

    /// <summary>The event fired and not yet answered (<see cref="AnswerEvent"/>), or null. While set no contract is
    /// accepted, travel is refused, no day passes and the skip stops at it. The setter is the store's seam.</summary>
    public PendingEvent? PendingEvent { get; internal set; }

    /// <summary>The pending event's table entry, null with none pending.</summary>
    public GangEvent? PendingEventDef => CareerEvents.Shipped.Of(PendingEvent?.Id);

    /// <summary>The day the last event fired, null before any; none fires within <see cref="CareerTunes.EventCooldownDays"/>
    /// of it. The setter is the store's seam.</summary>
    public int? LastEventDay { get; internal set; }

    /// <summary>The sortie an answered event asked for and nobody has flown yet, or null; a later one replaces it. It waits
    /// on nothing: <see cref="TakeEventSortie"/> flies it, and the camera plane rides the next contract taken. The setter is the store's seam.</summary>
    public EventSortieKind? PendingEventSortie { get; internal set; }

    // B16: the event sorties flown.

    /// <summary>The crew ids a pending pilot duel or mutiny flies against the gang: the duel's quarrelling pilot, or the
    /// mutiny's angry members. Those are taken at the answer, at most <see cref="CareerTunes.MutinyDeserters"/>. The setter is the store's seam.</summary>
    public IReadOnlyList<int> EventSortieCrew { get; internal set; } = Array.Empty<int>();

    /// <summary>The contract a flight check flies for <see cref="PendingEventSortie"/>, at the moored port's threat floor and
    /// world. The duel flies a duel and the mutiny a patrol. The merchant is a client defence for its fee or a cargo raid on the
    /// port's owner. The hunters are a base defence against a security company. Null for none, the camera plane, or no rebel left.</summary>
    public Contract? EventSortieContract
    {
        get
        {
            if (PendingEventSortie is not { } kind || kind == EventSortieKind.CameraPlane
                || (kind is EventSortieKind.PilotDuel or EventSortieKind.Mutiny && RebelsFor(kind).Count == 0))
            {
                return null;
            }

            var dice = CareerDice.For(Seed, EventSortieStream, Day);
            int threat = Tunes.ThreatFloorOf(Voyage.Moored.Region);
            var hunters = Factions.Shipped.All.Where(f => f.Kind == FactionKind.SecurityCompany && f.Id != Voyage.Moored.Nation).ToList();
            var (job, employer, target) = kind switch
            {
                EventSortieKind.PilotDuel => (JobType.Duel, null, null),
                EventSortieKind.MerchantDefence => (JobType.ClientDefence, Voyage.Moored.Nation, null),
                EventSortieKind.MerchantRaid => (JobType.CargoRaid, null, Voyage.Moored.Nation),
                EventSortieKind.Mutiny => (JobType.Patrol, null, null),
                _ => (JobType.Defence, (string?)null, hunters.Count == 0 ? null : hunters[dice.Range(1, 0, hunters.Count - 1)].Id),
            };
            int fee = kind == EventSortieKind.MerchantDefence
                ? (int)Math.Round(Tunes.FeeBand(threat).Min * Tunes.MerchantFeeShare, MidpointRounding.AwayFromZero)
                : 0;
            return new Contract(0, job, EmployerKind.Militia, threat, fee, Day, Day, dice.Next(0), Voyage.Moored.World,
                EmployerFaction: employer, TargetFaction: target, Event: kind);
        }
    }

    /// <summary>The members flying against the gang on the active pilot duel or mutiny, each in the gang plane it takes; empty
    /// on any other contract. The flight check seats neither them nor their planes.</summary>
    public IReadOnlyList<(CrewMember Member, int Plane)> EventRebels => RebelsFor(ActiveContract?.Event);

    /// <summary>The pending base defence as the contract a flight check flies (decision 16): no fee, the
    /// destination's threat floor, its world. It names no employer or target faction, and its employer
    /// kind is never read. Its seed is on the kind's own stream. Null with none pending.</summary>
    public Contract? DefenceContract => PendingDefence is { } port
        ? new Contract(0, JobType.Defence, EmployerKind.Militia, Tunes.ThreatFloorOf(port.Region), 0, Day, Day,
            CareerDice.For(Seed, PendingDefenceKind switch { DefenceKind.Ambush => "defence", DefenceKind.Collectors => "collectors", _ => "hunt" }, Day).Next(0), port.World)
        : null;

    /// <summary>Who flew which plane on the last applied sortie, the captain's included: the plane's
    /// build name to the crew id. Keyed by name, which stays put when an earlier plane leaves the
    /// gang; the flight check seats its default pilots from it.</summary>
    public IReadOnlyDictionary<string, int> LastPairing { get; internal set; } = new Dictionary<string, int>();

    /// <summary>The week number, which keys the shelf's stock.</summary>
    public int Week => Day / CareerTunes.DaysPerWeek;

    /// <summary>The next payday's day number.</summary>
    public int NextPayday => (Week + 1) * CareerTunes.DaysPerWeek;

    /// <summary>Whether any plane of the gang can fly a sortie.</summary>
    public bool AnyPlaneCanFly => _planes.Any(p => p.CanFly);

    /// <summary>Whether the active contract can be flown now: a plane can fly and the captain is fit.</summary>
    public bool CanFlyContract => ActiveContract != null && AnyPlaneCanFly && Hands.Captain.IsFit;

    /// <summary>The work queue and the hangar's fitting: every repair and refit, and the parts moved between hold and plane.</summary>
    public Workshop Workshop { get; }

    /// <summary>The gang's zeppelin: its module levels, the shipyard's work and the gas cells' state.</summary>
    public Zeppelin Zeppelin { get; }

    /// <summary>Whether the hangar deck is full. A save over the cap keeps every plane, and a sale still works.</summary>
    public bool HangarFull => _planes.Count >= Zeppelin.HangarDeckCap;

    /// <summary>The gang's standing with every faction, which the store saves.</summary>
    public Standing Standing { get; } = new();

    /// <summary>The active rival gangs and their aces' roster, rolled at the start and simulated each payday.
    /// The setter is the store's seam.</summary>
    public Rivals Rivals { get; internal set; } = new(0, Factions.None, AceNames.None);

    /// <summary>The most hidden items the board may reveal, <see cref="CareerTunes.RevealAll"/> or
    /// near it for all; a contract's own count goes through <see cref="Reveals"/>.</summary>
    public int RevealCap => Reveals(CareerTunes.RevealAll);

    /// <summary>The gang's heat and fame, the law's lines and fee.</summary>
    public Notoriety Notoriety { get; }

    /// <summary>A new career. <paramref name="starters"/> are the starting planes' builds, which
    /// the caller makes from <see cref="CareerTunes.StartingAirframes"/> and the stock loadouts.
    /// Each starts with <see cref="CareerTunes.StartingWear"/> of every zone lost. The starting crew
    /// is rolled from the seed.</summary>
    public static CareerState New(string name, ulong seed, IEnumerable<CustomPlaneDef> starters, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(starters);
        tunes ??= CareerTunes.Default;
        var state = new CareerState(name, seed, new Ledger(tunes.StartingCash, tunes.StartingDebt)) { Tunes = tunes };
        foreach (var build in starters)
        {
            var plane = new PlaneInstance(build);
            foreach (var zone in Enum.GetValues<ArmourZone>())
            {
                plane.SetZoneDamage(zone, (int)Math.Round(plane.ZoneCapacity(zone) * tunes.StartingWear));
            }

            state._planes.Add(plane);
        }

        state.Hands.EnlistStartingCrew();
        foreach (var port in state.Voyage.Ports)
        {
            port.Shelf.Restock(port.Seed, 0, tunes);
            port.Recruits.Restock(port.Seed, 0, tunes);
            port.Board.Refresh(port.Seed, 0, tunes);
        }

        state.Market.RollBrokers();
        state.Rivals = Rivals.Roll(seed, Factions.Shipped, AceNames.Shipped, tunes);
        return state;
    }

    /// <summary>A starting plane of <paramref name="airframe"/>, the <paramref name="index"/>-th of
    /// the gang: the airframe's stock armour spread evenly over its zones and the middle engine. It
    /// wears stock paint. Its guns and name come from <paramref name="fit"/>, the airframe's stock
    /// loadout, where given.</summary>
    public static CustomPlaneDef Starter(int airframe, int index, LoadoutDef? fit)
    {
        int presses = HangarEconomy.StockArmourUnits[airframe] / HangarEconomy.ArmourUnitsPerStep / 4;
        string type = fit is { Display.Length: > 0 } ? fit.Display : "Plane";
        var def = new CustomPlaneDef
        {
            Name = FormattableString.Invariant($"{type} {index + 1}"),
            Airframe = airframe,
            Engine = 1,
            ArmourNose = presses,
            ArmourTail = presses,
            ArmourLeftWing = presses,
            ArmourRightWing = presses,
        };
        def.LoadPatternDefaults(CustomPlaneDef.StockPattern);
        CustomPlaneBuild.LoadStockWeapons(def, fit);
        return def;
    }

    /// <summary>A bare plane of <paramref name="airframe"/> as the market sells it (decision 14): no
    /// engine, no guns, no armour and no hardpoints. It wears stock paint, as a fresh hangar build
    /// does, and cannot fly until the hangar fits an engine.</summary>
    public static CustomPlaneDef Bare(int airframe, string name)
    {
        var def = new CustomPlaneDef { Name = name, Airframe = airframe, Engine = CustomPlaneDef.EngineNone };
        def.LoadPatternDefaults(CustomPlaneDef.StockPattern);
        return def;
    }

    /// <summary>The points <paramref name="contract"/> offers: the radio room's plus its employer's tier's
    /// <see cref="CareerTunes.StandingNegotiationPoints"/>, never below none.</summary>
    public int NegotiationPointsFor(Contract contract) =>
        Math.Max(0, Zeppelin.NegotiationPoints + Tunes.StandingNegotiationPoints[Standing.TierOf((contract ?? throw new ArgumentNullException(nameof(contract))).EmployerFaction, Tunes)]);

    /// <summary>How many of a contract's <paramref name="hidden"/> items the board reveals. A fit
    /// operator of full skill reaches the room's reveal, a weaker one the tunes' cut less.</summary>
    public int Reveals(int hidden)
    {
        if (!Hands.RadioOperatorAboard)
        {
            return 0;
        }

        int shown = Math.Min(Math.Max(0, hidden), Zeppelin.AtLevel(Tunes.RadioRoomReveals, ZeppelinModule.RadioRoom));
        return Hands.RadioOperatorSkill >= Tunes.RadioOperatorFullSkill ? shown : Math.Max(0, shown - Tunes.WeakOperatorRevealCut);
    }

    /// <summary>Passes <paramref name="days"/> days in port. Each day refreshes every port's board and
    /// works the queue. It brings each hurt member and the shipyard's work a day nearer done. Each
    /// payday charges wages, upkeep and the debt, then restocks every port's shelf and recruit pool.
    /// No day passes while an event waits for its answer.</summary>
    public void AdvanceDays(int days)
    {
        if (PendingEvent == null)
        {
            AdvanceDays(days, inPort: true);
        }
    }

    /// <summary>
    /// Travels to <paramref name="portId"/>: pays <see cref="Voyage.TripQuote"/>'s fuel under <see cref="LedgerCategory.Fuel"/>,
    /// passes its days through <see cref="AdvanceDays"/> with the queue at the trip's rate, and moors there. The
    /// trip rolls an ambush at departure, which sets <see cref="PendingDefence"/>. Without one it rolls the trip's
    /// event on mooring, then the arrival's. Refused, changing nothing, for any refusal, which the returned trip names.
    /// </summary>
    public Trip Travel(string portId)
    {
        var trip = Voyage.TripQuote(portId);
        if (trip.Refusal != null)
        {
            return trip;
        }

        var to = CareerPorts.Of(portId)!;
        double tipped = Hands.TippedOff() ? Tunes.TipOffAmbushRise : 0;
        bool ambush = Voyage.Ambushes(to, tipped);
        Pay(LedgerCategory.Fuel, trip.Fuel, "to " + to.Name);
        AdvanceDays(trip.Days, inPort: false);
        Voyage.MoorAt(to.Id);

        // A defence a payday on the trip raised follows the zeppelin to its mooring; an ambush takes its place.
        PendingDefence = ambush || PendingDefence != null ? to : null;
        PendingDefenceKind = ambush ? DefenceKind.Ambush : PendingDefenceKind;
        Hands.ArriveCrew(trip.Days);
        if (!ambush)
        {
            RollEvent(EventTrigger.Trip);
            RollEvent(EventTrigger.Arrival);
        }

        return trip with { Ambush = ambush };
    }

    /// <summary>The first thing that happens as days pass, a tie going in <see cref="CareerEventKind"/>'s
    /// order. A plane or the gas cells leave the queue, at the rate moored here. The captain is fit
    /// again. Payday also restocks the port. The shipyard's work is done. A pending base defence comes
    /// first, then a pending event, each in no days, so the skip passes none.</summary>
    public CareerEvent NextEvent()
    {
        if (PendingDefence != null)
        {
            return new CareerEvent(CareerEventKind.BaseDefence, 0);
        }

        if (PendingEvent != null)
        {
            return new CareerEvent(CareerEventKind.Event, 0);
        }

        var events = new List<CareerEvent>();
        if (Workshop.NextDone() is { } done)
        {
            events.Add(done);
        }

        if (!Hands.Captain.IsFit)
        {
            events.Add(new CareerEvent(CareerEventKind.CaptainFit, Math.Max(1, Hands.Captain.InjuryDaysLeft)));
        }

        events.Add(new CareerEvent(CareerEventKind.Payday, NextPayday - Day));
        if (Zeppelin.Work is { } work)
        {
            events.Add(new CareerEvent(CareerEventKind.UpgradeDone, Math.Max(1, work.DaysLeft)));
        }

        return events.MinBy(e => e.Days);
    }

    /// <summary>Passes the days to <see cref="NextEvent"/> through <see cref="AdvanceDays"/> and returns it.</summary>
    public CareerEvent SkipToNextEvent()
    {
        var next = NextEvent();
        AdvanceDays(next.Days);
        return next;
    }

    /// <summary>Takes offer <paramref name="id"/> off the moored board as the active contract. Refused
    /// while another contract is active, a base defence or an event is pending, a <see cref="Spoils.PrizePending"/>, or the career is <see cref="Finished"/>.</summary>
    public Contract? Accept(int id)
    {
        if (Finished || ActiveContract != null || PendingDefence != null || PendingEvent != null || Spoils.PrizePending)
        {
            return null;
        }

        ActiveContract = Voyage.Board.Accept(id);
        if (ActiveContract != null)
        {
            Hands.Sabotage(ActiveContract);
        }

        // B16: the studio's camera plane rides the next contract taken.
        if (ActiveContract != null && PendingEventSortie == EventSortieKind.CameraPlane)
        {
            ActiveContract = ActiveContract with { Event = EventSortieKind.CameraPlane };
            ClearEventSortie();
        }

        return ActiveContract;
    }

    /// <summary>Takes offer <paramref name="id"/> as <see cref="Accept(int)"/> does, on <paramref name="terms"/>,
    /// which the debrief applies. Refused, the board unchanged, for a negative term or terms spending
    /// more than the offer's <see cref="NegotiationPointsFor"/>.</summary>
    public Contract? Accept(int id, Negotiation terms)
    {
        // Each term bounded first, so the sum cannot overflow past the check.
        int points = Voyage.Board.Offers.FirstOrDefault(c => c.Id == id) is { } offer ? NegotiationPointsFor(offer) : 0;
        bool inRange = new[] { terms.Fee, terms.Salvage, terms.Expenses, terms.NoQuestions }.All(t => t >= 0 && t <= points);
        if (!inRange || terms.Points > points || Accept(id) is not { } contract)
        {
            return null;
        }

        ActiveContract = contract with { Terms = terms };
        return ActiveContract;
    }

    /// <summary>Drops the active contract, which pays nothing. A base defence dropped is conceded, lost
    /// as a flown one is, the hunters' fight too. An event sortie dropped leaves its slot.</summary>
    public void AbandonContract()
    {
        if (ActiveContract?.Job == JobType.Defence)
        {
            EndDefence(lost: true, gasbagsLost: 0);
        }

        if (ActiveContract?.Event is { } kind && kind != EventSortieKind.CameraPlane)
        {
            ClearEventSortie();
        }

        ActiveContract = null;
    }

    /// <summary>Takes the pending base defence (<see cref="DefenceContract"/>) as the active contract, so
    /// the flight check flies it; the one taken already answers again. Null with none pending or the career <see cref="Finished"/>.</summary>
    public Contract? TakeDefence()
    {
        if (Finished)
        {
            return null;
        }

        if (ActiveContract != null)
        {
            return ActiveContract.Job == JobType.Defence ? ActiveContract : null;
        }

        ActiveContract = DefenceContract;
        return ActiveContract;
    }

    /// <summary>Takes the pending event sortie (<see cref="EventSortieContract"/>) as the active contract, so the flight check flies
    /// it; the one taken already answers again. Null while another contract, a base defence or an event waits, the career is
    /// <see cref="Finished"/>, or for the camera plane. A duel or mutiny with nobody left to fly is dropped.</summary>
    public Contract? TakeEventSortie()
    {
        if (Finished || PendingDefence != null || PendingEvent != null)
        {
            return null;
        }

        if (ActiveContract != null)
        {
            return ActiveContract.Event is { } kind && kind != EventSortieKind.CameraPlane ? ActiveContract : null;
        }

        ActiveContract = EventSortieContract;
        if (ActiveContract == null && PendingEventSortie is EventSortieKind.PilotDuel or EventSortieKind.Mutiny)
        {
            ClearEventSortie();
        }

        return ActiveContract;
    }

    /// <summary>Settles rival ace <paramref name="aceId"/> after a sortie of <paramref name="threat"/> skulls. Downed,
    /// its gang is beaten and its grudge rises by <see cref="CareerTunes.RivalGrudgePerAce"/>. Bailed out with room in
    /// the brig, it is captured and keeps its roster id; not bailed out, it is killed. Alive at the end, or bailed out
    /// with the brig full, it escapes (<see cref="Rivals.Escape"/>). Null for no such active ace.</summary>
    public AceFate? SettleAce(int aceId, bool downed, bool bailed, int threat)
    {
        if (Rivals.Ace(aceId) is not { State: AceState.Active } ace)
        {
            return null;
        }

        if (downed && Rivals.Of(ace.Gang) is { } rival)
        {
            rival.Grudge += Tunes.RivalGrudgePerAce;
            rival.Beaten = true;
        }

        if (downed && bailed && Spoils.Captives.Count < Zeppelin.BrigCap)
        {
            ace.State = AceState.Captive;
            int ransom = Tunes.CaptivePilotRansom * Tunes.AceRansomFactor * Math.Max(1, threat);
            Spoils.Imprison(new Captive(CareerDice.For(Seed, Captive.Stream, Day, -1, aceId).Next(0), CaptiveRank.Pilot, ransom, aceId, ace.Name, ace.Gang));
            return AceFate.Captured;
        }

        if (downed && !bailed)
        {
            ace.State = AceState.Dead;
            return AceFate.Killed;
        }

        Rivals.Escape(ace, Week, Tunes);
        return AceFate.Escaped;
    }

    /// <summary>Answers the pending event with choice <paramref name="choice"/> and applies its <see cref="EventChoice"/>. Cash and
    /// debt go on event ledger lines, a cost charged as a bill. Then come morale, standing, heat, fame and the grudge. Last come
    /// its member leaving, a hand joining while the quarters have room, the gas cells and the event sortie. The debt
    /// warning's payment comes when cash covers <see cref="ArrearsDue"/>. Null, changing nothing, with no event pending, no such
    /// choice or the career <see cref="Finished"/>.</summary>
    public EventChoice? AnswerEvent(int choice)
    {
        if (Finished || PendingEvent is not { } pending || PendingEventDef is not { } ev || choice < 0 || choice >= ev.Choices.Count)
        {
            return null;
        }

        var pick = ev.Choices[choice];
        var member = Hands.Member(pending.Crew);
        string note = "event " + ev.Id;
        PendingEvent = null;
        if (pick.Cash > 0)
        {
            Ledger.Earn(Day, LedgerCategory.Event, pick.Cash, note);
        }

        Ledger.Charge(Day, LedgerCategory.Event, -pick.Cash, note);
        Ledger.Owe(Day, LedgerCategory.Event, pick.Debt, note);
        if (member != null)
        {
            member.Morale += pick.Morale;
        }

        Hands.ShakeCrew(pick.CrewMorale);
        Standing.Change(pending.Faction, pick.Standing);
        Notoriety.Add(pick.Heat);
        Notoriety.Fame = Math.Max(0, Notoriety.Fame + pick.Fame);
        if (Rivals.Of(pending.Rival) is { } rival)
        {
            rival.Grudge += pick.Grudge;
        }

        if (pick.Leaves && member != null && Hands.Dismiss(member.Id))
        {
            Ledger.Earn(Day, LedgerCategory.Event, 0, FormattableString.Invariant($"{member.Name} left the crew at {Voyage.Moored.Name}"));
        }

        if (pick.Joins is { } role && !Hands.QuartersFull)
        {
            var hand = Hands.Enlist(CrewMember.Roll(role, CareerDice.For(Seed, "event-crew", Day), Tunes.RecruitSkill, Tunes));
            Ledger.Earn(Day, LedgerCategory.Event, 0, FormattableString.Invariant($"{hand.Name} joined the crew at {Voyage.Moored.Name}"));
        }

        if (pick.WreckCells)
        {
            Zeppelin.WreckGasCells();
        }

        PendingEventSortie = pick.Sortie ?? PendingEventSortie;
        if (pick.Sortie is { } asked)
        {
            // B16: who flies against the gang, fixed at the answer.
            EventSortieCrew = asked switch
            {
                EventSortieKind.PilotDuel when member != null => new[] { member.Id },
                EventSortieKind.Mutiny => Hands.AngryCrew.Take(Tunes.MutinyDeserters).Select(c => c.Id).ToArray(),
                _ => Array.Empty<int>(),
            };
        }

        if (pick.PayArrears && ArrearsDue > 0 && Ledger.CanAfford(ArrearsDue))
        {
            Ledger.TrySpend(Day, LedgerCategory.Event, Tunes.ArrearsPenalty, "the moneylender's penalty");
            Ledger.PayDebt(Day, MissedInstalment, "the missed instalment");
            MissedInstalment = 0;
        }

        return pick;
    }

    /// <summary>Applies a flown sortie to the career and closes the active contract. A met primary pays
    /// the fee (with the weather's share when flown), the tunes' bonus per secondary and each bonus objective
    /// met. A <see cref="SortieResult.Ferried"/> one is charged the ferry fee per plane flown and skull. Each
    /// plane takes its damage and kills, a crashed one a wreck. Each flier is credited (<see cref="Hands.AwardExperience"/>), each crashed one
    /// rolls for injury and the pairing becomes <see cref="LastPairing"/>. The wrecks fill
    /// <see cref="Spoils.Salvage"/>, fired stock leaves the hold, <see cref="Spoils.TakePrizes"/> runs and the days pass.</summary>
    public SortieOutcome CompleteSortie(SortieResult result, Func<int, LoadoutDef?>? stockFit = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        var contract = ActiveContract ?? throw new InvalidOperationException("no contract is active");
        // C23: what the sortie moves, read back before the days pass for the debrief.
        var (standingBefore, heatBefore, fameBefore) = (Standing.All.ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal), Notoriety.Heat, Notoriety.Fame);
        // The weather's share of the base fee is added as the board showed it (A3's ContractModifiers.Fee).
        var modifiers = ContractModifiers.Roll(contract, CareerWeather.None, Tunes);
        int weather = result.WeatherFlown ? (int)Math.Round(contract.Fee * Tunes.WeatherFeeShare, MidpointRounding.AwayFromZero) : 0;
        int fee = result.PrimaryMet ? contract.Terms.FeeOf(contract.Fee, Tunes) + weather : 0;

        // The bonus shares the base fee, so a Fee point pays once, not again per secondary.
        int bonus = result.PrimaryMet
            ? (int)Math.Round(contract.Fee * Tunes.SecondaryBonusShare * Math.Max(0, result.SecondariesMet), MidpointRounding.AwayFromZero)
            : 0;

        // B18: every bonus the contract rolled, met or not; the first Reveals of them the board showed.
        int shown = modifiers.BonusesShown(Reveals(modifiers.Hidden)).Count;
        var bonuses = modifiers.Bonuses
            .Select((b, i) => new BonusOutcome(b, result.PrimaryMet && result.BonusesMet.Contains(b.Kind), i < shown))
            .ToList();
        int bonusPay = bonuses.Where(b => b.Met).Sum(b => b.Objective.Pay);
        if (fee + bonus + bonusPay > 0)
        {
            Ledger.Earn(Day, LedgerCategory.ContractFee, fee + bonus + bonusPay, FormattableString.Invariant($"contract {contract.Id}"));
        }

        // B16: the studio pays for footage only from a camera plane brought through a met primary.
        int studio = contract.Event == EventSortieKind.CameraPlane && result.PrimaryMet && result.CameraFilmed
            ? (int)Math.Round(contract.Fee * Tunes.CameraPlaneFeeShare, MidpointRounding.AwayFromZero)
            : 0;
        if (studio > 0)
        {
            Ledger.Earn(Day, LedgerCategory.ContractFee, studio, "the studio's camera plane");
        }

        // A bill, after the fee: what cash cannot cover becomes debt. A base defence is flown at home and ferries nothing.
        bool defence = contract.Job == JobType.Defence;
        int ferry = result.Ferried && !defence ? result.Planes.Count * contract.Threat * Tunes.FerryFeePerThreat : 0;
        Ledger.Charge(Day, LedgerCategory.Ferry, ferry, FormattableString.Invariant($"{result.Planes.Count} plane(s) home from contract {contract.Id}"));

        int rounds = 0;
        int rockets = 0;
        var wrecked = new List<int>();
        int repairsBefore = RepairQuoteOf(result);
        foreach (var report in result.Planes)
        {
            var plane = _planes[report.Plane];
            plane.Sorties++;
            plane.Kills += report.Kills;
            plane.DamagedParts |= report.PartsHit;
            foreach (var zone in Enum.GetValues<ArmourZone>())
            {
                plane.Damage(zone, report.ZoneDamage[(int)zone]);
            }

            if (report.Crashed)
            {
                plane.Wreck();
                wrecked.Add(report.Plane);
            }

            foreach (var (line, n) in report.RoundsFired)
            {
                rounds += Hold.TakeRounds(line, n);
            }

            foreach (var (id, n) in report.RocketsFired)
            {
                rockets += Hold.TakeRockets(id, n);
            }
        }

        // B16: the rebels' planes held by reference, since a plane leaving the gang moves every later index. A downed one is a wreck.
        var rebels = result.Rebels.Where(r => r.Plane >= 0 && r.Plane < _planes.Count)
            .Select(r => (Report: r, Plane: _planes[r.Plane], Member: Hands.Member(r.Pilot))).ToList();
        foreach (var (report, plane, _) in rebels.Where(r => r.Report.Downed))
        {
            plane.Wreck();
            wrecked.Add(report.Plane);
        }

        CreditExpenses(contract, result, repairsBefore);

        // The award comes before anything that may take a pilot off the crew, so their last sortie counts.
        var pilotByPlane = result.Planes.Where(r => r.Pilot != null).ToDictionary(r => r.Plane, r => r.Pilot!.Value);
        Hands.AwardExperience(result, pilotByPlane);
        // A relaunched captain crashed twice keeps the worse of the rolls made at the downs.
        var injuries = result.Planes.Where(r => r.Crashed && (r.Pilot == null || r.Pilot != result.Turned))
            .GroupBy(r => r.Pilot)
            .SelectMany(g => g.Key == null ? g : g.OrderByDescending(r => r.Injury ?? InjuryOutcome.Unhurt).Take(1))
            .Select(Hands.RollInjury).OfType<CrewInjury>().ToList();
        var pairing = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (plane, pilot) in pilotByPlane)
        {
            pairing[_planes[plane].Build.Name] = pilot;
        }

        LastPairing = pairing;
        Spoils.RollSalvage(result, contract.Threat, contract.Terms.ExtraPicks(Tunes));
        var prizes = Spoils.TakePrizes(result, contract.Threat, stockFit);
        var captives = Spoils.TakeCaptives(result, contract);
        ActiveContract = null;
        var (plunder, cells) = defence ? EndDefence(lost: !result.PrimaryMet, result.GasbagsLost, result.HullLost) : (0, false);
        Hands.WeighSortie(contract, result.PrimaryMet, fee + bonus + bonusPay);
        Standing.Weigh(contract, result.PrimaryMet, Factions.Shipped, Tunes);

        // B13: a double-cross turns at the met primary, so its employer loses the contract's gain and more.
        if (modifiers.DoubleCross && result.PrimaryMet)
        {
            Standing.Change(contract.EmployerFaction, -(Tunes.StandingGain + Tunes.DoubleCrossStandingLoss));
        }

        // B16: a fight within the gang is nobody's business, so it draws neither heat nor fame.
        if (contract.Event is not (EventSortieKind.PilotDuel or EventSortieKind.Mutiny))
        {
            Notoriety.Weigh(contract, result);
        }

        Rivals.Weigh(contract, result, Tunes);
        // B12: each rival's ace flown, downed or still up, after the prisoners took their room in the brig.
        var aces = new Dictionary<int, AceFate>();
        foreach (var (id, downed, bailed) in result.EnemyDowns.Where(d => d.Ace != null).Select(d => (d.Ace!.Value, true, d.Bailed))
            .Concat(result.AcesAlive.Select(id => (id, false, false))))
        {
            if (SettleAce(id, downed, bailed, contract.Threat) is { } fate)
            {
                aces[id] = fate;
            }
        }

        // Last, since a traitor flown off takes a plane out of the list every report indexes.
        var traitor = Hands.SettleTraitor(result, contract.Threat);
        var deserters = SettleRebels(contract, rebels);
        if (contract.Event is { } flown && flown != EventSortieKind.CameraPlane)
        {
            ClearEventSortie();
        }
        var standing = standingBefore.Keys.Union(Standing.All.Keys, StringComparer.Ordinal)
            .Select(f => (f, Delta: Standing.Of(f) - standingBefore.GetValueOrDefault(f))).Where(s => s.Delta != 0)
            .ToDictionary(s => s.f, s => s.Delta, StringComparer.Ordinal);
        (int heat, int fame) = (Notoriety.Heat - heatBefore, Notoriety.Fame - fameBefore);

        // After the damage: the days work only planes left in the queue, never this sortie's fliers.
        // They pass under an event a payday raised while the contract waited.
        AdvanceDays(Tunes.SortieDays, inPort: true);
        return new SortieOutcome(fee, bonus, rounds, rockets, wrecked, injuries, ferry, prizes, plunder, cells)
        { Captives = captives, Bonuses = bonuses, Aces = aces, Traitor = traitor, Deserters = deserters, StudioPay = studio, Standing = standing, Heat = heat, Fame = fame };
    }

    /// <summary>Restores a saved career exactly; the store's seam.</summary>
    internal static CareerState Restore(string name, ulong seed, int day, Ledger ledger, IEnumerable<PlaneInstance> planes, Contract? active)
    {
        var state = new CareerState(name, seed, ledger) { Day = day, ActiveContract = active };
        state._planes.AddRange(planes);
        foreach (var port in state.Voyage.Ports)
        {
            port.Recruits.Restock(port.Seed, state.Week, state.Tunes);
        }

        return state;
    }

    /// <summary>Clears the pending base defence. A lost one is plundered of <see cref="CareerTunes.DefencePlunderShare"/>
    /// of the cash and wrecks the gas cells (decision 17). A won one wrecks them when any gas bag fell (decision 22).
    /// The collectors beaten clear the debt warning; the collectors winning with the hull down finish the career (decision 4).</summary>
    internal (int Plunder, bool CellsWrecked) EndDefence(bool lost, int gasbagsLost, bool hullLost = false)
    {
        string at = PendingDefence?.Name ?? Voyage.Moored.Name;
        bool collectors = PendingDefenceKind == DefenceKind.Collectors;
        PendingDefence = null;
        PendingDefenceKind = DefenceKind.Ambush;
        MissedInstalment = collectors && !lost ? 0 : MissedInstalment;
        if (collectors && lost && hullLost)
        {
            Finished = true;
            return (0, false);
        }

        int plunder = lost ? (int)Math.Round(Ledger.Cash * Tunes.DefencePlunderShare, MidpointRounding.AwayFromZero) : 0;
        if (plunder > 0)
        {
            Pay(LedgerCategory.Plunder, plunder, "raiders at " + at);
        }

        bool cells = lost || gasbagsLost > 0;
        if (cells)
        {
            Zeppelin.WreckGasCells();
        }

        return (plunder, cells);
    }

    /// <summary>Every purchase the captain makes, the modules' too; a finished career buys nothing.</summary>
    internal bool Pay(LedgerCategory category, int amount, string note) => !Finished && Ledger.TrySpend(Day, category, amount, note);

    /// <summary>A new plane's name: <paramref name="type"/> and the lowest number no plane of the gang, or found waiting, carries.</summary>
    internal string FreeName(string type) => Enumerable.Range(1, _planes.Count + Spoils.FoundPlanes.Count + 1)
        .Select(n => FormattableString.Invariant($"{type} {n}")).First(n => _planes.Concat(Spoils.FoundPlanes).All(p => p.Build.Name != n));

    /// <summary>Puts <paramref name="plane"/> on the hangar deck: a purchase, a salvage pick or a captured plane.</summary>
    internal void AddPlane(PlaneInstance plane) => _planes.Add(plane);

    /// <summary>Takes <paramref name="plane"/> out of the gang, its job out of the queue first: a sale, or a traitor or
    /// deserter flown off with it.</summary>
    internal void RemovePlane(PlaneInstance plane)
    {
        Workshop.Unqueue(plane);
        _planes.Remove(plane);
    }

    // Away from port the shipyard holds its work and the queue runs at the trip's rate. A finished career's calendar stops.
    private void AdvanceDays(int days, bool inPort)
    {
        for (int i = 0; i < days && !Finished; i++)
        {
            Day++;
            foreach (var port in Voyage.Ports)
            {
                port.Board.Refresh(port.Seed, Day, Tunes, Standing, Notoriety.Fame, Rivals.HeldAt(port.Port.Id, Day));
            }

            Hands.Heal();
            if (inPort)
            {
                Zeppelin.WorkShipyard();
            }

            Workshop.Work(Workshop.WorkHoursPerDay(inPort));
            Hands.DaysAway += inPort ? 0 : 1;
            if (Day % CareerTunes.DaysPerWeek == 0)
            {
                Payday();
                Notoriety.PayTheLaw(inPort);
                if (Notoriety.HuntOn)
                {
                    RaiseDefence(DefenceKind.Hunt);
                }

                if (inPort)
                {
                    RollEvent(EventTrigger.Payday);
                }
            }
        }
    }

    private void Payday()
    {
        bool wagesMet = Ledger.CanAfford(Hands.WageBill);
        Ledger.Charge(Day, LedgerCategory.Wages, Hands.WageBill);
        Ledger.Charge(Day, LedgerCategory.Upkeep, Zeppelin.WeeklyUpkeep);
        WeighDebt(Ledger.ServiceDebt(Day, Tunes));
        Hands.WeighWeek(wagesMet);
        foreach (var port in Voyage.Ports)
        {
            port.Shelf.Restock(port.Seed, Week, Tunes, Tunes.StandingStockFactors[Standing.TierOf(port.Port.Nation, Tunes)]);
            port.Recruits.Restock(port.Seed, Week, Tunes, HeatRules.RecruitLift(Notoriety.Fame, Tunes));
        }

        Market.RollBrokers();
        Rivals.Tick(Week, Day, Voyage.Ports, Tunes);
    }

    // The week's debt service (decision 11). A first short instalment stands as the warning and raises its event unless
    // another waits; a second while it stands sends the collectors. A cleared debt clears it.
    private void WeighDebt(int missed)
    {
        if (Ledger.Debt == 0 || !Tunes.Collectors)
        {
            MissedInstalment = 0;
        }
        else if (missed > 0 && MissedInstalment > 0)
        {
            RaiseDefence(DefenceKind.Collectors);
        }
        else if (missed > 0)
        {
            MissedInstalment = missed;

            // ponytail: a warning that finds another event waiting is on record but never shown; queue it if that bites.
            if (PendingEvent == null)
            {
                PendingEvent = new PendingEvent(CareerEvents.DebtWarning, Day);
                LastEventDay = Day;
            }
        }
    }

    // A base defence of kind at the mooring, unless one is pending or being flown.
    private void RaiseDefence(DefenceKind kind)
    {
        if (PendingDefence == null && ActiveContract?.Job != JobType.Defence)
        {
            PendingDefence = Voyage.Moored;
            PendingDefenceKind = kind;
        }
    }

    // An event of trigger fires unless one waits or the last fired within the cooldown.
    private void RollEvent(EventTrigger trigger)
    {
        if (PendingEvent != null || (LastEventDay is { } last && Day - last < Tunes.EventCooldownDays))
        {
            return;
        }

        PendingEvent = CareerEvents.Shipped.Roll(this, trigger);
        LastEventDay = PendingEvent != null ? Day : LastEventDay;
    }

    // The work queue's quote for every plane the sortie flew, at the current pairing.
    private int RepairQuoteOf(SortieResult result) => result.Planes.Sum(r => Workshop.ShopQuote(r.Plane).Cost);

    // The employer's negotiated share of the stock fired at catalogue price and of the repair quote
    // the sortie added. Slug has no price. It is credited whether or not the primary was met.
    private void CreditExpenses(Contract contract, SortieResult result, int repairsBefore)
    {
        double share = contract.Terms.ExpensesShare(Tunes);
        if (share <= 0)
        {
            return;
        }

        double stock = result.Planes.Sum(r =>
            r.RoundsFired.Where(p => Tunes.KindPriceFactor.ContainsKey(p.Key.Kind)).Sum(p => (double)p.Value * PortShelf.LotPrice(p.Key, Tunes) / PortShelf.RoundsPerLot)
            + r.RocketsFired.Sum(p => (double)p.Value * Tunes.RocketPrice(p.Key)));
        int repairs = Math.Max(0, RepairQuoteOf(result) - repairsBefore);
        int credit = (int)Math.Round((stock + repairs) * share, MidpointRounding.AwayFromZero);
        if (credit > 0)
        {
            Ledger.Earn(Day, LedgerCategory.Expenses, credit, FormattableString.Invariant($"contract {contract.Id}"));
        }
    }

    // B16: the event sortie's slot emptied, once flown, declined or spent on a contract.
    private void ClearEventSortie()
    {
        PendingEventSortie = null;
        EventSortieCrew = Array.Empty<int>();
    }

    // The fit members of EventSortieCrew who fly against the gang on a duel or mutiny of kind, each in a plane that can fly. A rebel
    // takes the plane they last flew, else the last one free. The captain's last plane, or the first, is never taken.
    private List<(CrewMember Member, int Plane)> RebelsFor(EventSortieKind? kind)
    {
        var rebels = new List<(CrewMember, int)>();
        if (kind is not (EventSortieKind.PilotDuel or EventSortieKind.Mutiny))
        {
            return rebels;
        }

        bool Flew(int plane, int crew) => LastPairing.TryGetValue(_planes[plane].Build.Name, out int id) && id == crew;
        var free = Enumerable.Range(0, _planes.Count).Where(i => _planes[i].CanFly).OrderBy(i => Flew(i, Hands.Captain.Id) ? 0 : 1).ToList();
        foreach (var member in EventSortieCrew.Select(id => Hands.Member(id)).OfType<CrewMember>().Where(c => c.IsFit))
        {
            if (free.Count < 2)
            {
                break;
            }

            int own = free.FindIndex(i => Flew(i, member.Id));
            int at = own > 0 ? own : free.Count - 1;
            rebels.Add((member, free[at]));
            free.RemoveAt(at);
        }

        return rebels;
    }

    // A pilot duel's opponent keeps their place: beaten, their morale falls, winning it rises. A mutiny's deserters leave the crew.
    // Downed, the plane already a wreck, each dies or, bailed out, goes to the brig while it has room. Still up, they get away with the plane.
    private List<TraitorOutcome> SettleRebels(Contract contract, List<(RebelReport Report, PlaneInstance Plane, CrewMember? Member)> rebels)
    {
        var fates = new List<TraitorOutcome>();
        foreach (var (report, plane, member) in rebels)
        {
            if (member == null)
            {
                continue;
            }

            if (contract.Event == EventSortieKind.PilotDuel)
            {
                member.Morale += report.Downed ? Tunes.DuelBeatenMorale : Tunes.DuelWonMorale;
                continue;
            }

            Hands.Dismiss(member.Id);
            if (!report.Downed)
            {
                RemovePlane(plane);
                fates.Add(new TraitorOutcome(member, AceFate.Escaped));
            }
            else if (report.Bailed && Spoils.Captives.Count < Zeppelin.BrigCap)
            {
                ulong seed = CareerDice.For(Seed, Captive.Stream, Day, -3, member.Id).Next(0);
                Spoils.Imprison(new Captive(seed, CaptiveRank.Pilot, Tunes.CaptivePilotRansom * Math.Max(1, contract.Threat), AceName: member.Name));
                fates.Add(new TraitorOutcome(member, AceFate.Captured));
            }
            else
            {
                fates.Add(new TraitorOutcome(member, AceFate.Killed));
            }
        }

        return fates;
    }
}
