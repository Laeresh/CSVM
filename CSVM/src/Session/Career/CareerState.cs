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

    /// <summary>The law's hunt at the mooring while <see cref="CareerState.HuntOn"/>; B15 flies its navy hull and ace.</summary>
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
    /// <summary>The name the gas cells' repair job takes in <see cref="Shop"/>, where a plane's build name stands.</summary>
    public const string GasCellsJob = "Gas cells";

    /// <summary>The dice stream an event sortie's contract is rolled on, keyed by the day (B16).</summary>
    public const string EventSortieStream = "event-sortie";

    private readonly List<PlaneInstance> _planes = new();
    private readonly List<CrewMember> _crew = new();
    private readonly List<ShopJob> _shop = new();
    private readonly List<SalvageItem> _salvage = new();
    private readonly List<PortState> _ports;
    private readonly HashSet<string> _brokers = new(StringComparer.Ordinal);
    private readonly Dictionary<GoodsKind, int> _cargo = new();
    private readonly List<PlaneInstance> _foundPlanes = new();
    private readonly List<ZeppelinPrize> _zeppelinPrizes = new();
    private readonly List<Captive> _captives = new();
    private PortState _moored;

    private CareerState(string name, ulong seed, Ledger ledger)
    {
        Name = name;
        Seed = seed;
        Ledger = ledger;
        _ports = CareerPorts.All.Select(p => new PortState(p, seed)).ToList();
        _moored = _ports[0];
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

    /// <summary>The crew in enlistment order, the captain first.</summary>
    public IReadOnlyList<CrewMember> Crew => _crew;

    public CrewMember Captain => _crew.First(c => c.Role == CrewRole.Captain);

    /// <summary>The id the next enlisted member takes; ids are never reused.</summary>
    public int NextCrewId { get; private set; }

    /// <summary>The weekly wages the Articles in force pay the crew (<see cref="Articles.WageOf"/>), which each payday charges.</summary>
    public int WageBill => _crew.Sum(c => Articles.WageOf(c, ArticlesMode, Tunes));

    /// <summary>The Articles in force, which this week's wages and shares are paid by; a new career's
    /// and an older save's are wages. The setter is the store's seam.</summary>
    public ArticlesMode ArticlesMode { get; internal set; }

    /// <summary>The Articles <see cref="SetArticles"/> signed for the coming week, in force from the
    /// next payday; null when none differ. The setter is the store's seam.</summary>
    public ArticlesMode? ArticlesSigned { get; internal set; }

    /// <summary>Days spent on a trip since the last payday; a payday after none raises morale for the
    /// week in port. The setter is the store's seam.</summary>
    public int DaysAway { get; internal set; }

    /// <summary>The members angry enough to join a mutiny (<see cref="Articles.Angry"/>), in crew order.</summary>
    public IReadOnlyList<CrewMember> AngryCrew => _crew.Where(c => Articles.Angry(c, Tunes)).ToList();

    /// <summary>Whether enough of the crew are angry at once for a mutiny: at least
    /// <see cref="CareerTunes.MutinyAngryShare"/> of the members past the captain, and at least
    /// <see cref="CareerTunes.MutinyMinAngry"/>. The career raises nothing on it; the mutiny event reads it.</summary>
    public bool MutinyBrewing
    {
        get
        {
            int angry = AngryCrew.Count;
            return angry >= Tunes.MutinyMinAngry && angry >= (_crew.Count - 1) * Tunes.MutinyAngryShare;
        }
    }

    public Hold Hold { get; } = new();

    /// <summary>The port the zeppelin is moored at; a new career starts at <see cref="CareerPorts.Start"/>.</summary>
    public Port Moored => _moored.Port;

    /// <summary>Every port's remembered shelf, pool and board, in <see cref="CareerPorts.All"/>'s order.</summary>
    public IReadOnlyList<PortState> Ports => _ports;

    /// <summary>The moored port's shelf.</summary>
    public PortShelf Shelf => _moored.Shelf;

    /// <summary>This week's candidates for hire at the moored port.</summary>
    public RecruitPool Recruits => _moored.Recruits;

    /// <summary>The moored port's board.</summary>
    public ContractBoard Board => _moored.Board;

    /// <summary>Whether a broker is at the moored port this week, paying <see cref="CareerTunes.BrokerSellRate"/>
    /// for salvage-marked hold parts.</summary>
    public bool BrokerInPort => BrokerAt(Moored);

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
            int threat = Tunes.ThreatFloorOf(Moored.Region);
            var hunters = Factions.Shipped.All.Where(f => f.Kind == FactionKind.SecurityCompany && f.Id != Moored.Nation).ToList();
            var (job, employer, target) = kind switch
            {
                EventSortieKind.PilotDuel => (JobType.Duel, null, null),
                EventSortieKind.MerchantDefence => (JobType.ClientDefence, Moored.Nation, null),
                EventSortieKind.MerchantRaid => (JobType.CargoRaid, null, Moored.Nation),
                EventSortieKind.Mutiny => (JobType.Patrol, null, null),
                _ => (JobType.Defence, (string?)null, hunters.Count == 0 ? null : hunters[dice.Range(1, 0, hunters.Count - 1)].Id),
            };
            int fee = kind == EventSortieKind.MerchantDefence
                ? (int)Math.Round(Tunes.FeeBand(threat).Min * Tunes.MerchantFeeShare, MidpointRounding.AwayFromZero)
                : 0;
            return new Contract(0, job, EmployerKind.Militia, threat, fee, Day, Day, dice.Next(0), Moored.World,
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
    public IReadOnlyDictionary<string, int> LastPairing { get; private set; } = new Dictionary<string, int>();

    /// <summary>The last won sortie's salvage pool, dearest first, until its picks are spent or the
    /// captain is done; empty otherwise.</summary>
    public IReadOnlyList<SalvageItem> Salvage => _salvage;

    /// <summary>The picks left on <see cref="Salvage"/>; zero once the pool is gone.</summary>
    public int SalvagePicks { get; private set; }

    /// <summary>The week number, which keys the shelf's stock.</summary>
    public int Week => Day / CareerTunes.DaysPerWeek;

    /// <summary>The next payday's day number.</summary>
    public int NextPayday => (Week + 1) * CareerTunes.DaysPerWeek;

    /// <summary>Whether any plane of the gang can fly a sortie.</summary>
    public bool AnyPlaneCanFly => _planes.Any(p => p.CanFly);

    /// <summary>Days until the hurt captain is fit to lead a sortie, 0 when fit (decision 7). No
    /// contract is flown before.</summary>
    public int CaptainDaysToFit => Captain.IsFit ? 0 : Math.Max(1, Captain.InjuryDaysLeft);

    /// <summary>Whether the active contract can be flown now: a plane can fly and the captain is fit.</summary>
    public bool CanFlyContract => ActiveContract != null && AnyPlaneCanFly && Captain.IsFit;

    /// <summary>The gang's one work queue in working order: every repair and refit (decision 27).</summary>
    public IReadOnlyList<ShopJob> Shop => _shop;

    /// <summary>Whether a fit mechanic is aboard. The queue's fixes are then billed in-house, and
    /// otherwise at the yard's price.</summary>
    public bool MechanicAboard => _crew.Any(c => c.Role == CrewRole.Mechanic && c.IsFit);

    /// <summary>The work queue's hours a day while moored here (<see cref="WorkHoursPerDay"/>).</summary>
    public int ShopHoursPerDay => WorkHoursPerDay(inPort: true);

    /// <summary>The gang's zeppelin: its module levels, the shipyard's work and the gas cells' state.</summary>
    public Zeppelin Zeppelin { get; } = new();

    /// <summary>The most planes the hangar deck keeps; buying or picking an airframe past it is refused.</summary>
    public int HangarDeckCap => ModuleValue(Tunes.HangarDeckCaps, ZeppelinModule.HangarDeck);

    /// <summary>The most crew the quarters hold, the captain counted; hiring past it is refused.</summary>
    public int CrewQuartersCap => ModuleValue(Tunes.CrewQuartersCaps, ZeppelinModule.CrewQuarters);

    /// <summary>Whether the hangar deck is full. A save over the cap keeps every plane, and a sale still works.</summary>
    public bool HangarFull => _planes.Count >= HangarDeckCap;

    /// <summary>Whether the crew quarters are full. A save over the cap keeps every member.</summary>
    public bool QuartersFull => _crew.Count >= CrewQuartersCap;

    /// <summary>Why the last <see cref="FitEngine"/>, <see cref="FitGun"/>, <see cref="FitArmour"/> or
    /// <see cref="FitHardpoints"/> was refused: overweight, cash or damaged armour. Null after a fit, and
    /// for a refusal the hangar's lists never offer. Not saved.</summary>
    public string? FitRefusal { get; private set; }

    /// <summary>The weekly upkeep: the tunes' base and their share per module level above 1.</summary>
    public int WeeklyUpkeep => Tunes.WeeklyUpkeep + (Tunes.UpkeepPerModuleLevel * Zeppelin.LevelsAboveFirst);

    /// <summary>The factor on a trip's days: the engines' level, times the wrecked cells' slowdown.</summary>
    public double TravelDaysFactor =>
        ModuleValue(Tunes.EngineDaysFactors, ZeppelinModule.Engines) * (Zeppelin.GasCellsWrecked ? Tunes.WreckedCellsDaysFactor : 1.0);

    /// <summary>The engines' factor on a trip's fuel per day.</summary>
    public double FuelPerDayFactor => ModuleValue(Tunes.EngineFuelFactors, ZeppelinModule.Engines);

    /// <summary>The gun deck's factor on the broadside; the base defence decides what it multiplies.</summary>
    public double GunDeckFactor => ModuleValue(Tunes.GunDeckFactors, ZeppelinModule.GunDeck);

    /// <summary>The gas cells' factor on the hull; the base defence decides what it multiplies.</summary>
    public double GasCellsHullFactor => ModuleValue(Tunes.GasCellsHullFactors, ZeppelinModule.GasCells);

    /// <summary>The gas cells' self-sealing in hp a second, 0 below level 3; the base defence applies it.</summary>
    public double GasCellsSealRate => ModuleValue(Tunes.GasCellsSealRates, ZeppelinModule.GasCells);

    /// <summary>The best fit gunner's skill, 0 without one; the base defence's gun deck aims by it.</summary>
    public int GunnerSkill => BestFitSkill(CrewRole.Gunner);

    /// <summary>The best fit navigator's skill, 0 without one.</summary>
    public int NavigatorSkill => BestFitSkill(CrewRole.Navigator);

    /// <summary>The navigator's factor on a trip's days, 1 without one; travel rounds the days and
    /// keeps at least one.</summary>
    public double NavigatorDaysFactor => 1 - (Tunes.NavigatorDaysCutPerSkill * NavigatorSkill);

    /// <summary>What the navigator takes off a trip's ambush chance, as a probability; 0 without one.</summary>
    public double NavigatorAmbushCut => Tunes.NavigatorAmbushCutPerSkill * NavigatorSkill;

    /// <summary>The most crates the cargo hold carries.</summary>
    public int CargoHoldCap => ModuleValue(Tunes.CargoHoldCaps, ZeppelinModule.CargoHold);

    /// <summary>The crates in the cargo hold by goods, none listed at zero.</summary>
    public IReadOnlyDictionary<GoodsKind, int> Crates => _cargo;

    /// <summary>The crates in the cargo hold; a capture stows no more than <see cref="CargoHoldCap"/>.</summary>
    public int CrateCount => _cargo.Values.Sum();

    /// <summary>Fitted planes found in captured cargo with the hangar deck full. Each waits for the
    /// captain to sell it (<see cref="SellFoundPlane"/>) or make room for it (<see cref="KeepFoundPlane"/>).</summary>
    public IReadOnlyList<PlaneInstance> FoundPlanes => _foundPlanes;

    /// <summary>Captured zeppelins waiting to be sold or ransomed (<see cref="SettleZeppelinPrize"/>).</summary>
    public IReadOnlyList<ZeppelinPrize> ZeppelinPrizes => _zeppelinPrizes;

    /// <summary>Whether a found plane or a captured zeppelin waits for the captain's call; no contract
    /// is accepted until none does.</summary>
    public bool PrizePending => _foundPlanes.Count > 0 || _zeppelinPrizes.Count > 0;

    /// <summary>The most captives the brig holds.</summary>
    public int BrigCap => ModuleValue(Tunes.BrigCaps, ZeppelinModule.Brig);

    /// <summary>The captives in the brig in the order taken, each waiting for <see cref="RansomCaptive"/>,
    /// <see cref="RecruitCaptive"/> or <see cref="ReleaseCaptive"/>.
    /// A full brig blocks nothing: the next capture's extra captives are released.</summary>
    public IReadOnlyList<Captive> Captives => _captives;

    /// <summary>The negotiation points the radio room gives every contract (decisions 2, 7); a contract's
    /// own are <see cref="NegotiationPointsFor"/>.</summary>
    public int NegotiationPoints => ModuleValue(Tunes.RadioRoomNegotiationPoints, ZeppelinModule.RadioRoom);

    /// <summary>The gang's standing with every faction, which the store saves.</summary>
    public Standing Standing { get; } = new();

    /// <summary>The active rival gangs and their aces' roster, rolled at the start and simulated each payday.
    /// The setter is the store's seam.</summary>
    public Rivals Rivals { get; internal set; } = new(0, Factions.None, AceNames.None);

    /// <summary>Whether a fit radio operator is aboard; without one the board reveals nothing.</summary>
    public bool RadioOperatorAboard => _crew.Any(c => c.Role == CrewRole.RadioOperator && c.IsFit);

    /// <summary>The best fit radio operator's skill, 0 without one.</summary>
    public int RadioOperatorSkill => BestFitSkill(CrewRole.RadioOperator);

    /// <summary>The most hidden items the board may reveal, <see cref="CareerTunes.RevealAll"/> or
    /// near it for all; a contract's own count goes through <see cref="Reveals"/>.</summary>
    public int RevealCap => Reveals(CareerTunes.RevealAll);

    // Heat and fame; the rules are Heat's.

    /// <summary>How wanted the gang is, 0 to <see cref="HeatRules.Max"/>, gang-wide. Each flown contract's
    /// <see cref="HeatRules.GainOf"/> adds, and a payday after a week with none takes the decay off.
    /// A new career and an older save start at 0. The setter is the store's seam.</summary>
    public int Heat { get; internal set; }

    /// <summary>The gang's fame, an open count each flown contract's <see cref="HeatRules.FameOf"/> adds to;
    /// it lifts the board's threat and the recruits' skill. The setter is the store's seam.</summary>
    public int Fame { get; internal set; }

    /// <summary>The region of the moored port at the last heat gain, null before any or once heat is 0.
    /// The setter is the store's seam.</summary>
    public CareerRegion? HeatRegion { get; internal set; }

    /// <summary>Whether heat was gained since the last payday, which then takes off no decay. The setter is the store's seam.</summary>
    public bool HeatThisWeek { get; internal set; }

    /// <summary>Whether bounty hunters are out, heat at <see cref="HeatRules.HuntersLine"/> or more. Nothing here acts on it.</summary>
    public bool HuntersOut => Heat >= HeatRules.HuntersLine;

    /// <summary>Whether lawful ports refuse mooring (<see cref="TripQuote"/>), heat at <see cref="HeatRules.ClosedLine"/> or more.</summary>
    public bool PortsClosed => Heat >= HeatRules.ClosedLine;

    /// <summary>The region hunted while <see cref="PortsClosed"/>: <see cref="HeatRegion"/>, whose trips also roll
    /// <see cref="HeatRules.Hunted"/>. Null otherwise.</summary>
    public CareerRegion? HuntedRegion => PortsClosed ? HeatRegion : null;

    /// <summary>Whether the law's hunt is on, heat at <see cref="HeatRules.HuntLine"/>. Nothing here acts on it.</summary>
    public bool HuntOn => Heat >= HeatRules.HuntLine;

    /// <summary>The weekly fee the moored port charges to look away, 0 at a port not lawful or below
    /// <see cref="HeatRules.FeeLine"/>. A payday spent moored charges it under <see cref="LedgerCategory.LawFee"/>.</summary>
    public int LawFee => HeatRules.Lawful(Moored, Factions.Shipped) ? HeatRules.LawFee(Heat, Tunes) : 0;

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

        state.EnlistStartingCrew();
        foreach (var port in state._ports)
        {
            port.Shelf.Restock(port.Seed, 0, tunes);
            port.Recruits.Restock(port.Seed, 0, tunes);
            port.Board.Refresh(port.Seed, 0, tunes);
        }

        state.RollBrokers();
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
        Math.Max(0, NegotiationPoints + Tunes.StandingNegotiationPoints[Standing.TierOf((contract ?? throw new ArgumentNullException(nameof(contract))).EmployerFaction, Tunes)]);

    /// <summary>How many of a contract's <paramref name="hidden"/> items the board reveals. A fit
    /// operator of full skill reaches the room's reveal, a weaker one the tunes' cut less.</summary>
    public int Reveals(int hidden)
    {
        if (!RadioOperatorAboard)
        {
            return 0;
        }

        int shown = Math.Min(Math.Max(0, hidden), ModuleValue(Tunes.RadioRoomReveals, ZeppelinModule.RadioRoom));
        return RadioOperatorSkill >= Tunes.RadioOperatorFullSkill ? shown : Math.Max(0, shown - Tunes.WeakOperatorRevealCut);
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

    /// <summary>The work queue's hours a day (decision 27). A fit mechanic aboard works the mechanics'
    /// hours summed times the machine shop's factor. Moored, that is times <see cref="CareerTunes.ShipyardWorkFactor"/>
    /// at a shipyard or <see cref="CareerTunes.PortWorkFactor"/> elsewhere. Without one the port's crew
    /// works <see cref="CareerTunes.YardHoursPerDay"/> moored and nobody works on a trip.</summary>
    public int WorkHoursPerDay(bool inPort)
    {
        double mechanics = _crew.Where(c => c.Role == CrewRole.Mechanic && c.IsFit).Sum(c => Tunes.MechanicHoursFor(c.Skill));
        if (mechanics == 0)
        {
            return inPort ? Tunes.YardHoursPerDay : 0;
        }

        double facilities = !inPort ? 1.0 : Moored.Shipyard ? Tunes.ShipyardWorkFactor : Tunes.PortWorkFactor;
        return (int)Math.Round(mechanics * ModuleValue(Tunes.MachineShopFactors, ZeppelinModule.MachineShop) * facilities, MidpointRounding.AwayFromZero);
    }

    /// <summary>The trip's days and fuel to <paramref name="portId"/>, and why <see cref="Travel"/> refuses
    /// it, or null; a port whose owner's standing is below <see cref="CareerTunes.MooringRefusedBelow"/> refuses. Days are <see cref="CareerTravel.BaseDays"/> times the zeppelin's and navigator's
    /// factors, rounded, at least one. Fuel is the tunes' per day times the engines' factor.</summary>
    public Trip TripQuote(string portId)
    {
        var to = CareerPorts.Of(portId);
        if (to == null || to == Moored)
        {
            return new Trip(0, 0, to == null ? "Unknown port" : "Already moored here");
        }

        double days = CareerTravel.BaseDays(CareerTravel.Km(Moored, to), Tunes) * TravelDaysFactor * NavigatorDaysFactor;
        var trip = new Trip(Math.Max(1, (int)Math.Round(days, MidpointRounding.AwayFromZero)), 0, null);
        trip = trip with { Fuel = (int)Math.Round(trip.Days * Tunes.FuelPerDay * FuelPerDayFactor, MidpointRounding.AwayFromZero) };
        return trip with
        {
            Refusal = Finished ? "The career is over"
                : PendingDefence != null ? "Raiders are closing in"
                : PendingEvent != null ? "An event waits for an answer"
                : ActiveContract != null ? "Fly the contract or abandon it first"
                : Zeppelin.InYard ? "The shipyard is at work"
                : !to.Lawless && Standing.Of(to.Nation) < Tunes.MooringRefusedBelow ? (Factions.Shipped.Of(to.Nation)?.Name ?? to.Nation) + " refuses the zeppelin a mooring"
                : PortsClosed && HeatRules.Lawful(to, Factions.Shipped) ? "The law has closed the port"
                : !Ledger.CanAfford(trip.Fuel) ? "Not enough cash for fuel"
                : null,
        };
    }

    /// <summary>
    /// Travels to <paramref name="portId"/>: pays <see cref="TripQuote"/>'s fuel under <see cref="LedgerCategory.Fuel"/>,
    /// passes its days through <see cref="AdvanceDays"/> with the queue at the trip's rate, and moors there. The
    /// trip rolls an ambush at departure, which sets <see cref="PendingDefence"/>. Without one it rolls the trip's
    /// event on mooring, then the arrival's. Refused, changing nothing, for any refusal, which the returned trip names.
    /// </summary>
    public Trip Travel(string portId)
    {
        var trip = TripQuote(portId);
        if (trip.Refusal != null)
        {
            return trip;
        }

        var to = CareerPorts.Of(portId)!;
        double tipped = TippedOff() ? Tunes.TipOffAmbushRise : 0;
        bool ambush = CareerTravel.Ambushed(Seed, Day, to, CareerTravel.AmbushChance(Tunes.ThreatFloorOf(to.Region), NavigatorAmbushCut, Tunes) + tipped)
            || (to.Region == HuntedRegion && HeatRules.Hunted(Seed, Day, to, Tunes));
        Pay(LedgerCategory.Fuel, trip.Fuel, "to " + to.Name);
        AdvanceDays(trip.Days, inPort: false);
        MoorAt(to.Id);

        // A defence a payday on the trip raised follows the zeppelin to its mooring; an ambush takes its place.
        PendingDefence = ambush || PendingDefence != null ? to : null;
        PendingDefenceKind = ambush ? DefenceKind.Ambush : PendingDefenceKind;
        ArriveCrew(trip.Days);
        if (!ambush)
        {
            RollEvent(EventTrigger.Trip);
            RollEvent(EventTrigger.Arrival);
        }

        return trip with { Ambush = ambush };
    }

    /// <summary>The hangar's repair of plane <paramref name="index"/>: <see cref="QueueRepair"/>, since
    /// the port yard works the one queue too (decision 27).</summary>
    public bool Repair(int index) => QueueRepair(index);

    /// <summary>What the queue bills for plane <paramref name="index"/>'s outstanding fixes, and the
    /// work hours they take. The bill is in-house while <see cref="MechanicAboard"/>, the yard's price
    /// otherwise. Hours already put into the current fix are not counted off.</summary>
    public (int Cost, int Hours) ShopQuote(int index)
    {
        var plane = _planes[index];
        var fixes = plane.Fixes(Tunes);
        return (fixes.Sum(f => RepairPrice(plane, f.Cost, MechanicAboard)), fixes.Sum(f => f.Hours));
    }

    /// <summary>The work hours left on plane <paramref name="index"/>'s job in the queue,
    /// its refit's included; 0 when it is not queued.</summary>
    public int ShopHoursLeft(int index)
    {
        int at = ShopIndex(_planes[index]);
        return at < 0 ? 0 : JobHours(_shop[at], _planes[index]) - _shop[at].Worked;
    }

    /// <summary>Whether plane <paramref name="index"/> stands in the queue for a repair, not
    /// a refit alone.</summary>
    public bool QueuedForRepair(int index) => ShopIndex(_planes[index]) is var at and >= 0 && _shop[at].Repair;

    /// <summary>Whether <see cref="QueueRepair"/> takes plane <paramref name="index"/>: it needs repair
    /// and is not queued for one. Cash must cover <see cref="ShopQuote"/> while a plane can fly; a
    /// grounded gang queues on credit, each unpaid bill becoming debt.</summary>
    public bool CanQueueRepair(int index) => QueueRepairRefusal(index) == null;

    /// <summary>Why <see cref="QueueRepair"/> refuses plane <paramref name="index"/>, or null when it takes it.</summary>
    public string? QueueRepairRefusal(int index) =>
        Finished ? "The career is over"
        : QueuedForRepair(index) ? "In the queue"
        : !_planes[index].NeedsRepair ? "Nothing to repair"
        : !Ledger.CanAfford(ShopQuote(index).Cost) && AnyPlaneCanFly ? "Not enough cash"
        : null;

    /// <summary>Queues every plane <see cref="QueueRepair"/> takes, in the gang's order, and returns how many it queued.</summary>
    public int QueueAllRepairs() => Enumerable.Range(0, _planes.Count).Count(QueueRepair);

    /// <summary>
    /// Puts plane <paramref name="index"/> at the end of the queue, where it cannot fly, or adds the
    /// repair to its queued refit. Each day <see cref="WorkHoursPerDay"/> go down the queue in order,
    /// fix by fix (<see cref="PlaneInstance.Fixes"/>). A fix is charged as a bill when done, at
    /// <see cref="ShopQuote"/>'s price that day. The plane leaves the queue with its last fix.
    /// </summary>
    public bool QueueRepair(int index)
    {
        if (!CanQueueRepair(index))
        {
            return false;
        }

        var plane = _planes[index];
        int at = ShopIndex(plane);
        if (at >= 0)
        {
            _shop[at] = _shop[at] with { Repair = true, Worked = 0 };
            return true;
        }

        _shop.Add(new ShopJob(plane.Build.Name, 0));
        plane.InShop = true;
        return true;
    }

    /// <summary>The work hours a refit turning <paramref name="before"/> into <paramref name="after"/>
    /// takes. An engine or gun into an empty slot takes its fix's hours, one replacing another takes
    /// <see cref="CareerTunes.RefitSwapFactor"/> of them, and one taken off <see cref="CareerTunes.RefitRemoveShare"/>.
    /// Armour goes on at the mechanic's rate and comes off at the remove share. Each hardpoint added or
    /// taken off takes <see cref="CareerTunes.HardpointHours"/>. Paint takes none.</summary>
    public int RefitHours(PlaneInstance before, PlaneInstance after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        int Part(bool had, bool has, bool same, int fit) => (had, has) switch
        {
            (false, true) => fit,
            (true, false) => (int)Math.Ceiling(fit * Tunes.RefitRemoveShare),
            (true, true) when !same => (int)Math.Ceiling(fit * Tunes.RefitSwapFactor),
            _ => 0,
        };

        var (from, to) = (FittedEngine(before), FittedEngine(after));
        int hours = Part(from != null, to != null, from == to, Tunes.EngineFixHours);
        for (int slot = 0; slot < CustomPlaneDef.GunSlots; slot++)
        {
            var (was, now) = (MountedGun(before, slot), MountedGun(after, slot));
            hours += Part(!was.Gun.IsEmpty, !now.Gun.IsEmpty, was == now, Tunes.GunFixHours);
        }

        var change = Enum.GetValues<ArmourZone>().Select(z => after.ZoneCapacity(z) - before.ZoneCapacity(z)).ToList();
        hours += (int)Math.Ceiling(change.Where(d => d > 0).Sum() / (double)Tunes.ArmourUnitsPerHour);
        hours += (int)Math.Ceiling(-change.Where(d => d < 0).Sum() * Tunes.RefitRemoveShare / Tunes.ArmourUnitsPerHour);
        int hardpoints = Math.Abs(after.Build.LeftHardpoints - before.Build.LeftHardpoints) + Math.Abs(after.Build.RightHardpoints - before.Build.RightHardpoints);
        return hours + (hardpoints * Tunes.HardpointHours);
    }

    /// <summary>Sets the work a refit of plane <paramref name="index"/> from <paramref name="before"/>, the
    /// plane as the refit found it, takes, and returns its <see cref="RefitHours"/>. They join the plane's
    /// job in the queue, or a new one at its end, and the plane is grounded until they are done.</summary>
    public int QueueRefit(int index, PlaneInstance before)
    {
        var plane = _planes[index];
        int hours = RefitHours(before, plane);
        AddRefit(plane, hours);
        return hours;
    }

    /// <summary>Renames plane <paramref name="index"/> to <paramref name="name"/> trimmed; its queued job and its last pilot
    /// pairing, both keyed by name, follow it. Refused, changing nothing, for a blank name, one past
    /// <see cref="CustomPlaneDef.MaxNameLength"/>, or one another plane, a found plane or the gas cells' job carries.</summary>
    public bool RenamePlane(int index, string name)
    {
        string to = (name ?? string.Empty).Trim();
        if (index < 0 || index >= _planes.Count || to.Length == 0 || to.Length > CustomPlaneDef.MaxNameLength || to == GasCellsJob
            || _planes.Concat(_foundPlanes).Any(p => p != _planes[index] && p.Build.Name == to))
        {
            return false;
        }

        string from = _planes[index].Build.Name;
        for (int i = 0; i < _shop.Count; i++)
        {
            _shop[i] = _shop[i].Plane == from ? _shop[i] with { Plane = to } : _shop[i];
        }

        if (LastPairing.TryGetValue(from, out int pilot))
        {
            var pairing = LastPairing.Where(p => p.Key != from).ToDictionary(p => p.Key, p => p.Value);
            pairing[to] = pilot;
            LastPairing = pairing;
        }

        _planes[index].Build.Name = to;
        return true;
    }

    /// <summary>Moves plane <paramref name="index"/> one place up the queue; false when it is first or not queued.</summary>
    public bool MoveRepairUp(int index)
    {
        int at = _shop.FindIndex(j => j.Plane == _planes[index].Build.Name);
        if (at <= 0)
        {
            return false;
        }

        (_shop[at - 1], _shop[at]) = (_shop[at], _shop[at - 1]);
        return true;
    }

    /// <summary>Moves plane <paramref name="index"/>'s job to the front of the queue. Each job keeps its
    /// worked hours. False when it is first or not queued.</summary>
    public bool MoveRepairFirst(int index)
    {
        int at = ShopIndex(_planes[index]);
        if (at <= 0)
        {
            return false;
        }

        var job = _shop[at];
        _shop.RemoveAt(at);
        _shop.Insert(0, job);
        return true;
    }

    /// <summary>Takes plane <paramref name="index"/>'s repair out of the queue with the fixes done so far;
    /// the hours put into its current fix are lost. A queued refit stays in the queue. False when it
    /// was not queued for a repair.</summary>
    public bool UnqueueRepair(int index)
    {
        var plane = _planes[index];
        int at = ShopIndex(plane);
        if (at < 0 || !_shop[at].Repair)
        {
            return false;
        }

        if (_shop[at].Refit > 0)
        {
            _shop[at] = _shop[at] with { Repair = false, Worked = 0 };
            return true;
        }

        return Unqueue(plane);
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
        int rate = ShopHoursPerDay;
        if (_shop.Count > 0 && rate > 0)
        {
            var front = _shop[0];
            int left = JobHours(front, _planes.Find(p => p.Build.Name == front.Plane)) - front.Worked;
            events.Add(new CareerEvent(CareerEventKind.ShopDone, Math.Max(1, (left + rate - 1) / rate), front.Plane));
        }

        if (!Captain.IsFit)
        {
            events.Add(new CareerEvent(CareerEventKind.CaptainFit, Math.Max(1, Captain.InjuryDaysLeft)));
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

    /// <summary>The remembered state of the port with <paramref name="portId"/>, or null.</summary>
    public PortState? PortAt(string portId) => _ports.Find(p => p.Port.Id == portId);

    /// <summary>The shipyard's price and days to raise <paramref name="module"/> one level (decision 11).</summary>
    public (int Cost, int Days) UpgradeQuote(ZeppelinModule module)
    {
        int step = Math.Clamp(Zeppelin.Level(module), 1, Zeppelin.MaxLevel - 1) - 1;
        return (Tunes.UpgradeCosts[step], Tunes.UpgradeDays[step]);
    }

    /// <summary>Why <see cref="Upgrade"/> refuses <paramref name="module"/>, or null when it takes it.</summary>
    public string? UpgradeRefusal(ZeppelinModule module) =>
        Zeppelin.Level(module) >= Zeppelin.MaxLevel ? "At its top level" : YardRefusal(UpgradeQuote(module).Cost);

    /// <summary>Pays <see cref="UpgradeQuote"/> and sets the moored shipyard raising <paramref name="module"/>
    /// a level, which applies when its days pass. The zeppelin cannot travel meanwhile; contracts still
    /// fly. Refused, changing nothing, for any <see cref="UpgradeRefusal"/>.</summary>
    public bool Upgrade(ZeppelinModule module)
    {
        if (UpgradeRefusal(module) != null)
        {
            return false;
        }

        var (cost, days) = UpgradeQuote(module);
        Pay(LedgerCategory.Fitting, cost, FormattableString.Invariant($"{module} to level {Zeppelin.Level(module) + 1}"));
        Zeppelin.Work = new YardWork(module, days);
        return true;
    }

    /// <summary>Why <see cref="RepairGasCells"/> refuses, or null when it takes the job.</summary>
    public string? GasCellsRepairRefusal() =>
        !Zeppelin.GasCellsWrecked ? "The gas cells are sound" : YardRefusal(Tunes.GasCellsRepairCost);

    /// <summary>Pays the shipyard to mend the wrecked gas cells over the tunes' days, taking them out of
    /// the mechanic's queue. It holds the shipyard as an upgrade does. Refused for any <see cref="GasCellsRepairRefusal"/>.</summary>
    public bool RepairGasCells()
    {
        if (GasCellsRepairRefusal() != null)
        {
            return false;
        }

        Pay(LedgerCategory.Repair, Tunes.GasCellsRepairCost, GasCellsJob);
        _shop.RemoveAll(j => j.Plane == GasCellsJob);
        Zeppelin.Work = new YardWork(ZeppelinModule.GasCells, Tunes.GasCellsRepairDays, Repair: true);
        return true;
    }

    /// <summary>Puts the wrecked gas cells at the end of the mechanic's queue as a <see cref="GasCellsJob"/>
    /// of the tunes' hours, billed at the in-house share when done. Refused with the cells sound, no
    /// fit mechanic, the job already queued, or the shipyard mending them.</summary>
    public bool QueueGasCells()
    {
        if (!Zeppelin.GasCellsWrecked || !MechanicAboard || _shop.Any(j => j.Plane == GasCellsJob) || Zeppelin.Work is { Repair: true })
        {
            return false;
        }

        // ponytail: a plane renamed to exactly GasCellsJob would share the job's key; give ShopJob a kind if that matters.
        _shop.Add(new ShopJob(GasCellsJob, 0, Tunes.GasCellsShopHours, Repair: false));
        return true;
    }

    /// <summary>Takes offer <paramref name="id"/> off the moored board as the active contract. Refused
    /// while another contract is active, a base defence or an event is pending, a <see cref="PrizePending"/>, or the career is <see cref="Finished"/>.</summary>
    public Contract? Accept(int id)
    {
        if (Finished || ActiveContract != null || PendingDefence != null || PendingEvent != null || PrizePending)
        {
            return null;
        }

        ActiveContract = Board.Accept(id);
        if (ActiveContract != null)
        {
            Sabotage(ActiveContract);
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
        int points = Board.Offers.FirstOrDefault(c => c.Id == id) is { } offer ? NegotiationPointsFor(offer) : 0;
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

    /// <summary>Adds <paramref name="member"/> to the crew under the next id and returns it.</summary>
    public CrewMember Enlist(CrewMember member)
    {
        ArgumentNullException.ThrowIfNull(member);
        if (member.Id >= 0 || (member.Role == CrewRole.Captain && _crew.Count > 0))
        {
            throw new InvalidOperationException($"{member.Name} cannot be enlisted");
        }

        member.Id = NextCrewId++;
        _crew.Add(member);
        return member;
    }

    /// <summary>Takes the member with <paramref name="id"/> off the crew. The captain never leaves. The
    /// last mechanic's leaving drops the gas cells' job, which only a mechanic or a shipyard takes; the
    /// planes stay queued for the port's crew.</summary>
    public bool Dismiss(int id)
    {
        if (_crew.RemoveAll(c => c.Id == id && c.Role != CrewRole.Captain) == 0)
        {
            return false;
        }

        if (!_crew.Any(c => c.Role == CrewRole.Mechanic))
        {
            _shop.RemoveAll(j => j.Plane == GasCellsJob);
        }

        return true;
    }

    /// <summary>Signs <paramref name="mode"/> as the Articles. They take effect at the next payday, so
    /// a week's pay is never switched under it; on day 0, before any pay, at once.</summary>
    public void SetArticles(ArticlesMode mode)
    {
        if (Day == 0)
        {
            ArticlesMode = mode;
        }

        ArticlesSigned = mode == ArticlesMode ? null : mode;
    }

    /// <summary>Hires <paramref name="candidate"/>, one of <see cref="Recruits"/>' candidates, at once
    /// for <see cref="HireFee"/>; the wage runs from the next payday. Null when it is not on offer, the
    /// quarters are full, cash cannot cover the fee or the career is <see cref="Finished"/>. A <see cref="PilotTraits.RivalAce"/> recruit is
    /// given a rival (<see cref="Rivals.Attach"/>).</summary>
    public CrewMember? Hire(CrewMember candidate)
    {
        if (candidate == null || Finished || QuartersFull || !Recruits.Candidates.Contains(candidate) || !Ledger.CanAfford(HireFee(candidate)))
        {
            return null;
        }

        Pay(LedgerCategory.Wages, HireFee(candidate), "hired " + candidate.Name);
        Recruits.Take(candidate);
        return Rivals.Attach(Enlist(candidate));
    }

    /// <summary>The one-off fee hiring <paramref name="candidate"/> costs: <see cref="CareerTunes.HireFeeWeeks"/>
    /// of its asking wage.</summary>
    public int HireFee(CrewMember candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return (int)Math.Round(candidate.Wage * Tunes.HireFeeWeeks, MidpointRounding.AwayFromZero);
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

        if (downed && bailed && _captives.Count < BrigCap)
        {
            ace.State = AceState.Captive;
            int ransom = Tunes.CaptivePilotRansom * Tunes.AceRansomFactor * Math.Max(1, threat);
            _captives.Add(new Captive(CareerDice.For(Seed, Captive.Stream, Day, -1, aceId).Next(0), CaptiveRank.Pilot, ransom, aceId, ace.Name, ace.Gang));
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

    /// <summary>The crew id of the wingman who turns on the captain in <paramref name="order"/>'s sortie, or null. It is the
    /// first traitor among its wingmen passing <see cref="CareerTunes.TraitorTurnChance"/> on the <c>"traitor-turn"</c> stream.
    /// The roll is keyed by the contract's seed and the member.</summary>
    public int? Turncoat(SortieOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.Seats.Skip(1).Select(s => _crew.Find(c => c.Id == s.Pilot.Id))
            .FirstOrDefault(c => c is { Traitor: true }
                && CareerDice.For(Seed, "traitor-turn", unchecked((long)order.Contract.Seed), c.Id).Unit(0) < Tunes.TraitorTurnChance)?.Id;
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
        var member = _crew.Find(c => c.Id == pending.Crew);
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

        ShakeCrew(pick.CrewMorale);
        Standing.Change(pending.Faction, pick.Standing);
        AddHeat(pick.Heat);
        Fame = Math.Max(0, Fame + pick.Fame);
        if (Rivals.Of(pending.Rival) is { } rival)
        {
            rival.Grudge += pick.Grudge;
        }

        if (pick.Leaves && member != null && Dismiss(member.Id))
        {
            Ledger.Earn(Day, LedgerCategory.Event, 0, FormattableString.Invariant($"{member.Name} left the crew at {Moored.Name}"));
        }

        if (pick.Joins is { } role && !QuartersFull)
        {
            var hand = Enlist(CrewMember.Roll(role, CareerDice.For(Seed, "event-crew", Day), Tunes.RecruitSkill, Tunes));
            Ledger.Earn(Day, LedgerCategory.Event, 0, FormattableString.Invariant($"{hand.Name} joined the crew at {Moored.Name}"));
        }

        if (pick.WreckCells)
        {
            WreckGasCells();
        }

        PendingEventSortie = pick.Sortie ?? PendingEventSortie;
        if (pick.Sortie is { } asked)
        {
            // B16: who flies against the gang, fixed at the answer.
            EventSortieCrew = asked switch
            {
                EventSortieKind.PilotDuel when member != null => new[] { member.Id },
                EventSortieKind.Mutiny => AngryCrew.Take(Tunes.MutinyDeserters).Select(c => c.Id).ToArray(),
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

    /// <summary>Whether a broker is at <paramref name="port"/> this week; C22's port page reads it.</summary>
    public bool BrokerAt(Port port) => _brokers.Contains((port ?? throw new ArgumentNullException(nameof(port))).Id);

    /// <summary>What the gang pays for something the catalogue prices at <paramref name="catalogue"/>,
    /// less the best fit quartermaster's cut by skill, times the moored port owner's <see cref="CareerTunes.StandingPriceFactors"/>.
    /// Every price at the port's shelf and market goes through here.</summary>
    public int BuyPrice(int catalogue) => (int)Math.Round(
        catalogue * (1 - (Tunes.QuartermasterBuyCutPerSkill * QuartermasterSkill())) * Tunes.StandingPriceFactors[Standing.TierOf(Moored.Nation, Tunes)],
        MidpointRounding.AwayFromZero);

    /// <summary>What the port pays for something the catalogue prices at <paramref name="catalogue"/>:
    /// the tunes' sell rate, times their damaged share for a damaged part. The best fit quartermaster
    /// raises it by skill. A <paramref name="salvaged"/> part fetches the broker's rate while one is in
    /// port. Every sale goes through here.</summary>
    public int SellPrice(int catalogue, bool damaged = false, bool salvaged = false) => (int)Math.Round(
        catalogue * (salvaged && BrokerInPort ? Tunes.BrokerSellRate : Tunes.SellRate) * (damaged ? Tunes.DamagedSellShare : 1.0)
        * (1 + (Tunes.QuartermasterSellRisePerSkill * QuartermasterSkill())),
        MidpointRounding.AwayFromZero);

    /// <summary>Buys <paramref name="lots"/> lots of specialist rounds into the hold. Refused, changing
    /// nothing, when the shelf lacks them or cash cannot cover them.</summary>
    public bool BuyRounds(AmmoLine line, int lots)
    {
        if (lots <= 0 || lots > Shelf.LotsOf(line)
            || !Pay(LedgerCategory.Ammunition, lots * BuyPrice(PortShelf.LotPrice(line, Tunes)), Describe(line, lots * PortShelf.RoundsPerLot)))
        {
            return false;
        }

        Shelf.TakeRounds(line, lots);
        Hold.AddRounds(line, lots * PortShelf.RoundsPerLot);
        return true;
    }

    /// <summary>Buys <paramref name="count"/> rockets into the hold, refused as <see cref="BuyRounds"/> is.</summary>
    public bool BuyRockets(string weaponId, int count)
    {
        if (count <= 0 || count > Shelf.RocketsOf(weaponId)
            || !Pay(LedgerCategory.Ammunition, count * BuyPrice(Tunes.RocketPrice(weaponId)), FormattableString.Invariant($"{count} x {weaponId}")))
        {
            return false;
        }

        Shelf.TakeRockets(weaponId, count);
        Hold.AddRockets(weaponId, count);
        return true;
    }

    /// <summary>Buys a bare <paramref name="airframe"/> off the market into the gang's planes, named
    /// <paramref name="type"/> and the lowest number no plane carries. Null when refused as
    /// <see cref="BuyRounds"/> is, or with the hangar deck full.</summary>
    public PlaneInstance? BuyAirframe(int airframe, string type)
    {
        string name = FreeName(type);
        if (HangarFull || Shelf.AirframesOf(airframe) == 0 || !Pay(LedgerCategory.Market, BuyPrice(HangarEconomy.Airframes[airframe].Cost), name))
        {
            return null;
        }

        Shelf.TakeAirframe(airframe);
        var plane = new PlaneInstance(Bare(airframe, name));
        _planes.Add(plane);
        return plane;
    }

    /// <summary>Buys <paramref name="count"/> guns of <paramref name="calibre"/> into the hold,
    /// refused as <see cref="BuyRounds"/> is.</summary>
    public bool BuyGuns(int calibre, int count)
    {
        var guns = new GunStock(calibre);
        if (count <= 0 || count > Shelf.GunsOf(calibre) || !Pay(LedgerCategory.Market, count * BuyPrice(guns.CataloguePrice), Describe(guns, count)))
        {
            return false;
        }

        Shelf.TakeGuns(calibre, count);
        Hold.AddGuns(guns, count);
        return true;
    }

    /// <summary>Buys one <paramref name="engine"/> into the hold, refused as <see cref="BuyRounds"/> is.</summary>
    public bool BuyEngine(EngineStock engine)
    {
        engine = engine.As(false);
        if (Shelf.EnginesOf(engine) == 0 || !Pay(LedgerCategory.Market, BuyPrice(engine.CataloguePrice), Describe(engine, 1)))
        {
            return false;
        }

        Shelf.TakeEngine(engine);
        Hold.AddEngines(engine, 1);
        return true;
    }

    /// <summary>Sells <paramref name="lots"/> lots of specialist rounds out of the hold. Slug is
    /// never sold (decision 42); refused, too, when the hold lacks the rounds.</summary>
    public bool SellRounds(AmmoLine line, int lots)
    {
        if (line.Kind == AmmoKind.Slug || lots <= 0 || lots * PortShelf.RoundsPerLot > Hold.RoundsOf(line))
        {
            return false;
        }

        Hold.TakeRounds(line, lots * PortShelf.RoundsPerLot);
        Ledger.Earn(Day, LedgerCategory.Sale, lots * SellPrice(PortShelf.LotPrice(line, Tunes)), Describe(line, lots * PortShelf.RoundsPerLot));
        return true;
    }

    /// <summary>Sells <paramref name="count"/> rockets out of the hold as <see cref="SellGuns"/> does;
    /// refused when it lacks them.</summary>
    public bool SellRockets(string weaponId, int count)
    {
        if (count <= 0 || count > Hold.RocketsOf(weaponId))
        {
            return false;
        }

        int marked = Hold.SalvagedRocketsOf(weaponId);
        Hold.TakeRockets(weaponId, count, BrokerInPort);
        Ledger.Earn(Day, LedgerCategory.Sale, SalePrice(Tunes.RocketPrice(weaponId), false, count, marked - Hold.SalvagedRocketsOf(weaponId)), FormattableString.Invariant($"{count} x {weaponId}"));
        return true;
    }

    /// <summary>Sells <paramref name="count"/> loose guns out of the hold, a damaged one at the
    /// damaged price; refused when the hold lacks them. With a broker in port the salvage-marked go
    /// first, at the broker's rate; otherwise the unmarked go first, so the mark waits for a broker.</summary>
    public bool SellGuns(GunStock guns, int count)
    {
        if (count <= 0 || count > Hold.GunsOf(guns))
        {
            return false;
        }

        int marked = Hold.SalvagedGunsOf(guns);
        Hold.TakeGuns(guns, count, BrokerInPort);
        Ledger.Earn(Day, LedgerCategory.Sale, SalePrice(guns.CataloguePrice, guns.Damaged, count, marked - Hold.SalvagedGunsOf(guns)), Describe(guns, count));
        return true;
    }

    /// <summary>Sells one loose engine out of the hold, as <see cref="SellGuns"/> does.</summary>
    public bool SellEngine(EngineStock engine)
    {
        int marked = Hold.SalvagedEnginesOf(engine);
        if (Hold.TakeEngines(engine, 1, BrokerInPort) == 0)
        {
            return false;
        }

        Ledger.Earn(Day, LedgerCategory.Sale, SalePrice(engine.CataloguePrice, engine.Damaged, 1, marked - Hold.SalvagedEnginesOf(engine)), Describe(engine, 1));
        return true;
    }

    /// <summary>Whether <see cref="SellPlane"/> takes plane <paramref name="index"/>: another plane can fly.</summary>
    public bool CanSellPlane(int index) =>
        index >= 0 && index < _planes.Count && _planes.Where((_, i) => i != index).Any(p => p.CanFly);

    /// <summary>What the port pays for plane <paramref name="index"/> in <see cref="SellPlane"/>.</summary>
    public int PlaneSalePrice(int index) => SellPrice(_planes[index].BareValue);

    /// <summary>
    /// Sells plane <paramref name="index"/>. Its engine and guns go to the hold first, damaged ones
    /// as damaged; the airframe sells with its hardpoints and the armour it still holds. Refused when
    /// no other plane could then fly, so a sale never grounds the gang. Later planes move down one index.
    /// </summary>
    public bool SellPlane(int index)
    {
        if (!CanSellPlane(index))
        {
            return false;
        }

        SellOff(_planes[index]);
        return true;
    }

    /// <summary>One crate of <paramref name="kind"/> at the moored port (<see cref="Cargo.PortPrice"/>),
    /// raised as <see cref="SellPrice"/> raises a sale by the quartermaster's skill.</summary>
    public int CargoPrice(GoodsKind kind) => (int)Math.Round(
        Cargo.PortPrice(kind, Moored, Tunes) * (1 + (Tunes.QuartermasterSellRisePerSkill * QuartermasterSkill())),
        MidpointRounding.AwayFromZero);

    /// <summary>Sells <paramref name="count"/> crates of <paramref name="kind"/> out of the cargo hold at
    /// <see cref="CargoPrice"/>; refused when the hold lacks them.</summary>
    public bool SellCargo(GoodsKind kind, int count)
    {
        int held = _cargo.GetValueOrDefault(kind);
        if (count <= 0 || count > held)
        {
            return false;
        }

        StowCrates(kind, -count);
        Ledger.Earn(Day, LedgerCategory.Sale, count * CargoPrice(kind), FormattableString.Invariant($"{count} x {kind} crate"));
        return true;
    }

    /// <summary>What <see cref="SellFoundPlane"/> pays for found plane <paramref name="found"/>.</summary>
    public int FoundPlaneSalePrice(int found) => SellPrice(_foundPlanes[found].BareValue);

    /// <summary>Sells found plane <paramref name="found"/> as <see cref="SellPlane"/> sells a plane, its
    /// engine and guns into the hold. False for no such plane.</summary>
    public bool SellFoundPlane(int found)
    {
        if (found < 0 || found >= _foundPlanes.Count)
        {
            return false;
        }

        SellOff(_foundPlanes[found]);
        _foundPlanes.RemoveAt(found);
        return true;
    }

    /// <summary>Moves found plane <paramref name="found"/> onto the hangar deck, first selling gang plane
    /// <paramref name="sell"/> as <see cref="SellPlane"/> does when given. That sale may leave only the
    /// found plane able to fly. Refused, changing nothing, while the deck would still be full.</summary>
    public bool KeepFoundPlane(int found, int? sell = null)
    {
        if (found < 0 || found >= _foundPlanes.Count || _planes.Count - (sell == null ? 0 : 1) >= HangarDeckCap)
        {
            return false;
        }

        var plane = _foundPlanes[found];
        if (sell is { } index)
        {
            if (index < 0 || index >= _planes.Count || !(CanSellPlane(index) || plane.CanFly))
            {
                return false;
            }

            SellOff(_planes[index]);
        }

        _foundPlanes.RemoveAt(found);
        _planes.Add(plane);
        return true;
    }

    /// <summary>Sells captured zeppelin <paramref name="index"/> for its price, or takes its
    /// <see cref="ZeppelinPrize.Ransom"/> under <see cref="LedgerCategory.Ransom"/>. False for no such prize.</summary>
    public bool SettleZeppelinPrize(int index, bool ransom)
    {
        if (index < 0 || index >= _zeppelinPrizes.Count)
        {
            return false;
        }

        var prize = _zeppelinPrizes[index];
        _zeppelinPrizes.RemoveAt(index);
        Ledger.Earn(Day, ransom ? LedgerCategory.Ransom : LedgerCategory.Sale, ransom ? prize.Ransom(Tunes) : prize.Price, "zeppelin " + prize.Node);
        return true;
    }

    /// <summary>Ransoms captive <paramref name="index"/> at the moored port, any port paying, for its
    /// <see cref="Captive.Ransom"/> under <see cref="LedgerCategory.Ransom"/>. A rival ace goes back to its gang,
    /// its grudge kept. False for no such captive.</summary>
    public bool RansomCaptive(int index)
    {
        if (TakeCaptive(index) is not { } captive)
        {
            return false;
        }

        if (CapturedAce(captive) is { } ace)
        {
            ace.State = AceState.Active;
        }

        Ledger.Earn(Day, LedgerCategory.Ransom, captive.Ransom, FormattableString.Invariant($"captive {captive.Rank} at {Moored.Id}"));
        return true;
    }

    /// <summary>Recruits captive <paramref name="index"/> into the crew for no fee, the wage running from the next payday,
    /// as <see cref="Captive.Recruit"/> rolls it. A rival ace's roster entry becomes <see cref="AceState.Defected"/> and its
    /// gang's grudge rises by <see cref="CareerTunes.CaptiveRecruitGrudge"/>. Null, changing nothing, for no such captive,
    /// the quarters full or the career <see cref="Finished"/>.</summary>
    public CrewMember? RecruitCaptive(int index)
    {
        if (Finished || QuartersFull || TakeCaptive(index) is not { } captive)
        {
            return null;
        }

        var ace = CapturedAce(captive);
        var member = Enlist(captive.Recruit(ace, AceNames.Shipped, Tunes));
        if (ace != null)
        {
            ace.State = AceState.Defected;
            GrudgeOf(ace.Gang, Tunes.CaptiveRecruitGrudge);
        }

        return member;
    }

    /// <summary>Releases captive <paramref name="index"/> at the moored port: its faction's standing rises by
    /// <see cref="CareerTunes.CaptiveReleaseStanding"/> and fame by <see cref="CareerTunes.CaptiveReleaseFame"/>. A rival ace
    /// goes back to its gang, its grudge flag cleared, and the gang's grudge falls by <see cref="CareerTunes.CaptiveReleaseGrudgeCut"/>.
    /// False for no such captive or the career <see cref="Finished"/>.</summary>
    public bool ReleaseCaptive(int index)
    {
        if (Finished || TakeCaptive(index) is not { } captive)
        {
            return false;
        }

        Standing.Change(captive.Faction, Tunes.CaptiveReleaseStanding);
        Fame += Tunes.CaptiveReleaseFame;
        if (CapturedAce(captive) is { } ace)
        {
            ace.State = AceState.Active;
            ace.Grudge = false;
            GrudgeOf(ace.Gang, -Tunes.CaptiveReleaseGrudgeCut);
        }

        return true;
    }

    /// <summary>What plane <paramref name="index"/>'s engine bay can take. Its own engine (null for
    /// none) comes first, then none when it has one, then each hold engine that fits its airframe.</summary>
    public IReadOnlyList<EngineStock?> EngineChoices(int index)
    {
        var plane = _planes[index];
        var fitted = FittedEngine(plane);
        var choices = new List<EngineStock?> { fitted };
        if (fitted != null)
        {
            choices.Add(null);
        }

        choices.AddRange(Hold.Engines.Select(p => p.Key).Where(e => e.Fits(plane.Build.Airframe) && e != fitted).Select(e => (EngineStock?)e));
        return choices;
    }

    /// <summary>
    /// Fits <paramref name="engine"/> out of the hold to plane <paramref name="index"/>, or takes its
    /// engine off when null. The engine taken off goes to the hold as it was, damaged or whole, and the
    /// plane's engine damage becomes the fitted engine's. Refused, changing nothing, when the hold lacks
    /// the engine, it does not fit the airframe, or the plane would end up overweight.
    /// </summary>
    public bool FitEngine(int index, EngineStock? engine)
    {
        FitRefusal = null;
        var plane = _planes[index];
        var fitted = FittedEngine(plane);
        if (engine == fitted || (engine is { } wanted && (!wanted.Fits(plane.Build.Airframe) || Hold.EnginesOf(wanted) == 0))
            || !Refit(plane, b => b.Engine = engine?.Id ?? CustomPlaneDef.EngineNone, 0))
        {
            return false;
        }

        if (fitted is { } old)
        {
            Hold.AddEngines(old, 1);
        }

        if (engine is { } fit)
        {
            Hold.TakeEngines(fit, 1);
        }

        plane.DamagedParts = Mark(plane.DamagedParts, PlaneParts.Engine, engine?.Damaged == true);
        return true;
    }

    /// <summary>What gun slot <paramref name="slot"/> of plane <paramref name="index"/> can mount. Its
    /// own gun comes first, then an empty slot when it has one. Then come each calibre's single and
    /// twin, whole or damaged, the hold has the barrels for once the slot's own are back in it.</summary>
    public IReadOnlyList<(GunChoice Gun, bool Damaged)> GunChoices(int index, int slot)
    {
        var plane = _planes[index];
        var mounted = MountedGun(plane, slot);
        var choices = new List<(GunChoice Gun, bool Damaged)> { mounted };
        if (!mounted.Gun.IsEmpty)
        {
            choices.Add((default, false));
        }

        var stocks = Hold.Guns.Select(p => p.Key).ToHashSet();
        if (mounted.Gun.Calibre is { } calibre)
        {
            stocks.Add(new GunStock(calibre, mounted.Damaged));
        }

        foreach (var stock in stocks.OrderBy(s => s.Calibre).ThenBy(s => s.Damaged))
        {
            foreach (bool twin in new[] { false, true })
            {
                var pick = (new GunChoice(stock.Calibre, twin), stock.Damaged);
                if (pick != mounted && BarrelsFor(plane, slot, stock) >= (twin ? 2 : 1))
                {
                    choices.Add(pick);
                }
            }
        }

        return choices;
    }

    /// <summary>Mounts <paramref name="gun"/> in slot <paramref name="slot"/> of plane <paramref name="index"/>
    /// out of the hold's <paramref name="damaged"/> or whole barrels, a twin taking two. Empty takes the
    /// gun off, and a gun taken off goes to the hold as it was. Refused, changing nothing, when the hold lacks the
    /// barrels or the plane would end up overweight. A turret slot charges nothing: the turret
    /// column's extra prices the mount, which comes with the airframe.</summary>
    public bool FitGun(int index, int slot, GunChoice gun, bool damaged)
    {
        FitRefusal = null;
        if (slot < 0 || slot >= CustomPlaneDef.GunSlots)
        {
            return false;
        }

        var plane = _planes[index];
        var mounted = MountedGun(plane, slot);
        damaged &= !gun.IsEmpty;
        var stock = new GunStock(gun.Calibre ?? 0, damaged);
        if ((gun, damaged) == mounted || (!gun.IsEmpty && BarrelsFor(plane, slot, stock) < Barrels(gun))
            || !Refit(plane, b => b.Guns[slot] = gun, 0))
        {
            return false;
        }

        Hold.AddGun(mounted.Gun, mounted.Damaged);
        if (!gun.IsEmpty)
        {
            Hold.TakeGuns(stock, Barrels(gun));
        }

        plane.DamagedParts = Mark(plane.DamagedParts, PlaneInstance.GunPart(slot), damaged);
        return true;
    }

    /// <summary>Sets plane <paramref name="index"/>'s <paramref name="zone"/> to <paramref name="presses"/>,
    /// the two wings together as the ARMOR tab sets them. A press added is bought at the catalogue
    /// price; one taken off refunds nothing. Refused, changing nothing, when cash cannot cover it or
    /// the plane would end up overweight. Presses never come off below the zone's damaged units.</summary>
    public bool FitArmour(int index, ArmourZone zone, int presses)
    {
        FitRefusal = null;
        var plane = _planes[index];
        presses = Math.Clamp(presses, 0, CustomPlaneDef.MaxArmourUnits);
        var zones = zone is ArmourZone.LeftWing or ArmourZone.RightWing ? new[] { ArmourZone.LeftWing, ArmourZone.RightWing } : new[] { zone };
        int added = zones.Sum(z => Math.Max(0, presses - Presses(plane, z)));
        if (!zones.Any(z => Presses(plane, z) != presses))
        {
            return false;
        }

        if (!zones.All(z => presses * HangarEconomy.ArmourUnitsPerStep >= plane.ZoneDamage(z)))
        {
            FitRefusal = "The armour taken off is damaged: repair it first";
            return false;
        }

        return Refit(plane, b => Array.ForEach(zones, z => SetPresses(b, z, presses)), BuyPrice(added * HangarEconomy.ArmourStepCost));
    }

    /// <summary>Sets plane <paramref name="index"/>'s hardpoints on <paramref name="wing"/> (0 left,
    /// 1 right) to <paramref name="count"/>, bought and refused as <see cref="FitArmour"/> buys and refuses.</summary>
    public bool FitHardpoints(int index, int wing, int count)
    {
        FitRefusal = null;
        var plane = _planes[index];
        count = Math.Clamp(count, 0, CustomPlaneDef.MaxHardpointsPerWing);
        int had = wing == 0 ? plane.Build.LeftHardpoints : plane.Build.RightHardpoints;
        return count != had && Refit(
            plane,
            b =>
            {
                if (wing == 0)
                {
                    b.LeftHardpoints = count;
                }
                else
                {
                    b.RightHardpoints = count;
                }
            },
            BuyPrice(Math.Max(0, count - had) * HangarEconomy.HardpointCost));
    }

    /// <summary>Copies plane <paramref name="index"/>'s paint scheme (pattern, colours and shades) onto
    /// every other plane of the gang (decision 13). Decals stay each plane's own; a plane whose airframe
    /// cannot wear the pattern keeps its own and takes the colours. No gang livery is kept, so a plane
    /// that joins later arrives in its own paint. Every plane, the source too, leaves its shipped skins
    /// for that paint. False when the gang has no other plane.</summary>
    public bool PaintGang(int index)
    {
        var from = _planes[index].Build;
        var others = _planes.Select(p => p.Build).Where(b => !ReferenceEquals(b, from)).ToList();
        if (others.Count == 0)
        {
            return false;
        }

        _planes.ForEach(p => p.ShippedSkins = false);
        foreach (var to in others)
        {
            if (HangarPaintTables.Default.Available(from.PaintPattern, to.Airframe))
            {
                to.PaintPattern = from.PaintPattern;
            }

            from.PaintColours.CopyTo(to.PaintColours, 0);
            from.PaintShades.CopyTo(to.PaintShades, 0);
        }

        return true;
    }

    /// <summary>What the port pays at once for salvage <paramref name="item"/>: the sell rate on each of its count.</summary>
    public int SalvageSalePrice(SalvageItem item) => item.Count * SellPrice(item.UnitPrice(Tunes));

    /// <summary>Spends one pick on salvage item <paramref name="index"/> (decision 19): into the hold with
    /// the salvage mark, or sold at once at the port's rate when <paramref name="sell"/>. A picked airframe joins bare, named <paramref name="type"/>
    /// and the lowest free number, in the enemy's shipped skins (<see cref="PlaneInstance.ShippedSkins"/>).
    /// The last pick, or the pool's last item, ends the salvage and the employer takes what is left.
    /// Refused with no pick left or no such item, and an airframe kept with the hangar deck full.</summary>
    public bool PickSalvage(int index, bool sell, string type = "Plane")
    {
        if (SalvagePicks <= 0 || index < 0 || index >= _salvage.Count)
        {
            return false;
        }

        var item = _salvage[index];
        if (!sell && item.Kind == SalvageKind.Airframe && HangarFull)
        {
            return false;
        }

        if (sell)
        {
            Ledger.Earn(Day, LedgerCategory.Sale, SalvageSalePrice(item), FormattableString.Invariant($"salvage: {item.Count} x {item.Kind}"));
            PayShares(SalvageSalePrice(item), "of a salvage sale");
        }
        else if (item.Kind == SalvageKind.Gun)
        {
            Hold.AddGun(item.Gun, false, salvaged: true);
        }
        else if (item.Kind == SalvageKind.Engine)
        {
            Hold.AddEngines(EngineStock.Of(item.Airframe, item.Engine), 1, salvaged: true);
        }
        else if (item.Kind == SalvageKind.Rockets)
        {
            Hold.AddRockets(item.Rocket, item.Rockets, salvaged: true);
        }
        else
        {
            _planes.Add(new PlaneInstance(Bare(item.Airframe, FreeName(type))) { ShippedSkins = true });
        }

        _salvage.RemoveAt(index);
        if (--SalvagePicks == 0 || _salvage.Count == 0)
        {
            EndSalvage();
        }

        return true;
    }

    /// <summary>Ends the salvage: the picks left and the pool go to the employer.</summary>
    public void EndSalvage()
    {
        _salvage.Clear();
        SalvagePicks = 0;
    }

    /// <summary>
    /// Credits a flown sortie to its crew. <paramref name="pilotByPlane"/> maps a plane index to the
    /// id of its flier. That member adds the plane's sortie and kills. A pilot also banks the
    /// tunes' experience for both, crashed or not; the captain banks none. A plane with no entry, or
    /// an id no longer on the crew, credits nobody.
    /// </summary>
    public void AwardExperience(SortieResult result, IReadOnlyDictionary<int, int> pilotByPlane)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(pilotByPlane);
        // A relaunched captain flies two planes in one sortie, credited once.
        var credited = new HashSet<int>();
        foreach (var report in result.Planes)
        {
            var member = pilotByPlane.TryGetValue(report.Plane, out int id) ? _crew.Find(c => c.Id == id) : null;
            if (member == null || member.IsGroundCrew)
            {
                continue;
            }

            bool first = credited.Add(member.Id);
            member.Sorties += first ? 1 : 0;
            member.Kills += report.Kills;
            if (member.IsPilot)
            {
                member.Experience += (first ? Tunes.ExperiencePerSortie : 0) + (Tunes.ExperiencePerKill * report.Kills);
            }
        }
    }

    /// <summary>Raises pilot <paramref name="id"/>'s <paramref name="skill"/> by one point, paying
    /// the tunes' cost for its current rating out of banked experience. The asking wage rises by
    /// <see cref="CareerTunes.RaiseWageShare"/> of the step a recruit's wage takes for that point.
    /// Refused for anyone but a pilot, a skill already at <see cref="CrewMember.MaxSkill"/>, or too little experience.</summary>
    public bool RaiseSkill(int id, PilotSkill skill)
    {
        var pilot = _crew.Find(c => c.Id == id);
        if (pilot is not { IsPilot: true } || pilot[skill] >= CrewMember.MaxSkill)
        {
            return false;
        }

        int cost = Tunes.SkillPointCosts[pilot[skill]];
        if (pilot.Experience < cost)
        {
            return false;
        }

        int before = Tunes.WageFor(CrewRole.Pilot, Skills(pilot).Average());
        pilot.Experience -= cost;
        pilot[skill]++;
        int step = Tunes.WageFor(CrewRole.Pilot, Skills(pilot).Average()) - before;
        pilot.Wage += (int)Math.Round(step * Tunes.RaiseWageShare, MidpointRounding.AwayFromZero);
        return true;

        static IEnumerable<int> Skills(CrewMember p) => Enum.GetValues<PilotSkill>().Select(s => p[s]);
    }

    /// <summary>Applies a flown sortie to the career and closes the active contract. A met primary pays
    /// the fee (with the weather's share when flown), the tunes' bonus per secondary and each bonus objective
    /// met. A <see cref="SortieResult.Ferried"/> one is charged the ferry fee per plane flown and skull. Each
    /// plane takes its damage and kills, a crashed one a wreck. Each flier is credited (<see cref="AwardExperience"/>), each crashed one
    /// rolls for injury and the pairing becomes <see cref="LastPairing"/>. The wrecks fill
    /// <see cref="Salvage"/>, fired stock leaves the hold, <see cref="TakePrizes"/> runs and the days pass.</summary>
    public SortieOutcome CompleteSortie(SortieResult result, Func<int, LoadoutDef?>? stockFit = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        var contract = ActiveContract ?? throw new InvalidOperationException("no contract is active");
        // C23: what the sortie moves, read back before the days pass for the debrief.
        var (standingBefore, heatBefore, fameBefore) = (Standing.All.ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal), Heat, Fame);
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
            .Select(r => (Report: r, Plane: _planes[r.Plane], Member: _crew.Find(c => c.Id == r.Pilot))).ToList();
        foreach (var (report, plane, _) in rebels.Where(r => r.Report.Downed))
        {
            plane.Wreck();
            wrecked.Add(report.Plane);
        }

        CreditExpenses(contract, result, repairsBefore);

        // The award comes before anything that may take a pilot off the crew, so their last sortie counts.
        var pilotByPlane = result.Planes.Where(r => r.Pilot != null).ToDictionary(r => r.Plane, r => r.Pilot!.Value);
        AwardExperience(result, pilotByPlane);
        // A relaunched captain crashed twice keeps the worse of the rolls made at the downs.
        var injuries = result.Planes.Where(r => r.Crashed && (r.Pilot == null || r.Pilot != result.Turned))
            .GroupBy(r => r.Pilot)
            .SelectMany(g => g.Key == null ? g : g.OrderByDescending(r => r.Injury ?? InjuryOutcome.Unhurt).Take(1))
            .Select(RollInjury).OfType<CrewInjury>().ToList();
        var pairing = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (plane, pilot) in pilotByPlane)
        {
            pairing[_planes[plane].Build.Name] = pilot;
        }

        LastPairing = pairing;
        RollSalvage(result, contract.Threat, contract.Terms.ExtraPicks(Tunes));
        var prizes = TakePrizes(result, contract.Threat, stockFit);
        var captives = TakeCaptives(result, contract);
        ActiveContract = null;
        var (plunder, cells) = defence ? EndDefence(lost: !result.PrimaryMet, result.GasbagsLost, result.HullLost) : (0, false);
        WeighSortie(contract, result.PrimaryMet, fee + bonus + bonusPay);
        Standing.Weigh(contract, result.PrimaryMet, Factions.Shipped, Tunes);

        // B13: a double-cross turns at the met primary, so its employer loses the contract's gain and more.
        if (modifiers.DoubleCross && result.PrimaryMet)
        {
            Standing.Change(contract.EmployerFaction, -(Tunes.StandingGain + Tunes.DoubleCrossStandingLoss));
        }

        // B16: a fight within the gang is nobody's business, so it draws neither heat nor fame.
        if (contract.Event is not (EventSortieKind.PilotDuel or EventSortieKind.Mutiny))
        {
            WeighHeat(contract, result);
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
        var traitor = SettleTraitor(result, contract.Threat);
        var deserters = SettleRebels(contract, rebels);
        if (contract.Event is { } flown && flown != EventSortieKind.CameraPlane)
        {
            ClearEventSortie();
        }
        var standing = standingBefore.Keys.Union(Standing.All.Keys, StringComparer.Ordinal)
            .Select(f => (f, Delta: Standing.Of(f) - standingBefore.GetValueOrDefault(f))).Where(s => s.Delta != 0)
            .ToDictionary(s => s.f, s => s.Delta, StringComparer.Ordinal);
        (int heat, int fame) = (Heat - heatBefore, Fame - fameBefore);

        // After the damage: the days work only planes left in the queue, never this sortie's fliers.
        // They pass under an event a payday raised while the contract waited.
        AdvanceDays(Tunes.SortieDays, inPort: true);
        return new SortieOutcome(fee, bonus, rounds, rockets, wrecked, injuries, ferry, prizes, plunder, cells)
        { Captives = captives, Bonuses = bonuses, Aces = aces, Traitor = traitor, Deserters = deserters, StudioPay = studio, Standing = standing, Heat = heat, Fame = fame };
    }

    /// <summary>Whether a broker turns up at the port of <paramref name="portSeed"/> (<see cref="PortState.Seed"/>)
    /// for <paramref name="week"/>, at <see cref="CareerTunes.BrokerChance"/>. Pure in the seed and the week.</summary>
    internal static bool RollsBroker(ulong portSeed, int week, CareerTunes tunes) =>
        CareerDice.For(portSeed, "broker", week).Unit(0) < tunes.BrokerChance;

    /// <summary>What an injury draw <paramref name="roll"/> in [0, 1) comes to on the odds row the
    /// bail-out and a <paramref name="heavy"/> plane pick. A captain is never killed: that roll is
    /// badly hurt. Pure, so the session rolls it at the down (decision 15).</summary>
    internal static InjuryOutcome InjuryOf(double roll, bool bailed, bool heavy, bool captain, CareerTunes tunes)
    {
        var odds = (bailed, heavy) switch
        {
            (true, false) => tunes.BailedInjuryOdds,
            (true, true) => tunes.BailedHeavyInjuryOdds,
            (false, false) => tunes.RodeDownInjuryOdds,
            _ => tunes.RodeDownHeavyInjuryOdds,
        };
        var outcome = roll < odds.Killed ? InjuryOutcome.Killed
            : roll < odds.Killed + odds.BadlyHurt ? InjuryOutcome.BadlyHurt
            : roll < odds.Killed + odds.BadlyHurt + odds.Wounded ? InjuryOutcome.Wounded
            : InjuryOutcome.Unhurt;
        return outcome == InjuryOutcome.Killed && captain ? InjuryOutcome.BadlyHurt : outcome;
    }

    /// <summary>Whether a plane that lost <paramref name="lost"/> armour units of its
    /// <paramref name="capacity"/> was shot to pieces (<see cref="CareerTunes.HeavyDamageShare"/>).</summary>
    internal static bool HeavyDamage(int lost, int capacity, CareerTunes tunes) =>
        lost > 0 && lost >= tunes.HeavyDamageShare * capacity;

    /// <summary>Restores a saved career exactly; the store's seam.</summary>
    internal static CareerState Restore(string name, ulong seed, int day, Ledger ledger, IEnumerable<PlaneInstance> planes, Contract? active)
    {
        var state = new CareerState(name, seed, ledger) { Day = day, ActiveContract = active };
        state._planes.AddRange(planes);
        foreach (var port in state._ports)
        {
            port.Recruits.Restock(port.Seed, state.Week, state.Tunes);
        }

        return state;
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

    /// <summary>Restores a saved crew and its last pairing exactly; the store's seam.</summary>
    internal void RestoreCrew(IEnumerable<CrewMember> crew, int nextId, IReadOnlyDictionary<string, int> pairing)
    {
        _crew.AddRange(crew);
        NextCrewId = nextId;
        LastPairing = pairing;
    }

    /// <summary>Restores a saved repair queue; the store's seam. A job whose plane has left the gang
    /// is dropped.</summary>
    internal void RestoreShop(IEnumerable<ShopJob> jobs)
    {
        foreach (var job in jobs)
        {
            if (_planes.Find(p => p.Build.Name == job.Plane) is { InShop: false } plane)
            {
                _shop.Add(job);
                plane.InShop = true;
            }
            else if (job.Plane == GasCellsJob && Zeppelin.GasCellsWrecked && !_shop.Contains(job))
            {
                _shop.Add(job);
            }
        }
    }

    /// <summary>Queues a version 3 save's yard days of plane <paramref name="index"/> as refit hours at
    /// <see cref="CareerTunes.YardHoursPerDay"/>, which the yard then worked; the store's seam.</summary>
    internal void RestoreYardDays(int index, int days) => AddRefit(_planes[index], days * Tunes.YardHoursPerDay);

    /// <summary>Puts a broker at <paramref name="port"/> for this week; the store's seam.</summary>
    internal void RestoreBroker(Port port) => _brokers.Add(port.Id);

    /// <summary>Wrecks the gas cells, which slows travel until repaired; the base defence's seam.</summary>
    internal void WreckGasCells() => Zeppelin.GasCellsWrecked = true;

    /// <summary>Restores the saved crates, the found planes and the captured zeppelins waiting for a
    /// call; the store's seam.</summary>
    internal void RestorePrizes(IEnumerable<KeyValuePair<GoodsKind, int>> crates, IEnumerable<PlaneInstance> found, IEnumerable<ZeppelinPrize> zeppelins)
    {
        foreach (var (kind, n) in crates)
        {
            StowCrates(kind, Math.Max(0, n));
        }

        _foundPlanes.AddRange(found);
        _zeppelinPrizes.AddRange(zeppelins);
    }

    /// <summary>Restores the saved brig; the store's seam. A save over the cap keeps every captive.</summary>
    internal void RestoreCaptives(IEnumerable<Captive> captives) => _captives.AddRange(captives);

    /// <summary>Puts a sortie's captives in the brig, met primary or not, rolled by <see cref="Captive.Roll"/> from the
    /// contract's target faction. Pilots go in before crew, each in boarding order, up to <see cref="BrigCap"/>; the rest are released.</summary>
    internal CaptiveOutcome TakeCaptives(SortieResult result, Contract contract)
    {
        var taken = result.Prizes
            .SelectMany((prize, p) => Enumerable.Range(0, Math.Max(0, prize.Captives))
                .Select(i => Captive.Roll(Seed, Day, p, i, contract.Threat, Tunes, contract.TargetFaction)))
            .OrderByDescending(c => c.Rank)
            .ToList();
        var held = taken.Take(Math.Max(0, BrigCap - _captives.Count)).ToList();
        _captives.AddRange(held);
        return new CaptiveOutcome(held, taken.Skip(held.Count).ToList());
    }

    /// <summary>Clears the pending base defence. A lost one is plundered of <see cref="CareerTunes.DefencePlunderShare"/>
    /// of the cash and wrecks the gas cells (decision 17). A won one wrecks them when any gas bag fell (decision 22).
    /// The collectors beaten clear the debt warning; the collectors winning with the hull down finish the career (decision 4).</summary>
    internal (int Plunder, bool CellsWrecked) EndDefence(bool lost, int gasbagsLost, bool hullLost = false)
    {
        string at = PendingDefence?.Name ?? Moored.Name;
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
            WreckGasCells();
        }

        return (plunder, cells);
    }

    /// <summary>Restores a saved salvage pool and its picks exactly; the store's seam.</summary>
    internal void RestoreSalvage(IEnumerable<SalvageItem> pool, int picks)
    {
        _salvage.AddRange(pool);
        SalvagePicks = _salvage.Count > 0 ? picks : 0;
    }

    /// <summary>Takes a sortie's capture, met primary or not. Crates go into the cargo hold dearest first up to
    /// <see cref="CargoHoldCap"/>, the rest sold at once at <see cref="Cargo.AtOncePrice"/>. A captured
    /// zeppelin joins <see cref="ZeppelinPrizes"/> at <paramref name="threat"/> skulls' price. A captured
    /// transport rolls <see cref="Cargo.FoundAirframe"/>, a <see cref="Starter"/> build of <paramref name="stockFit"/>'s fit.
    /// It joins the planes unworn, or waits in <see cref="FoundPlanes"/>; no lookup leaves it gunless.</summary>
    internal PrizeOutcome TakePrizes(SortieResult result, int threat, Func<int, LoadoutDef?>? stockFit)
    {
        var stowed = new Dictionary<GoodsKind, int>();
        var sold = new Dictionary<GoodsKind, int>();
        foreach (var (kind, n) in result.Crates.Where(c => c.Value > 0).OrderByDescending(c => Cargo.BasePrice(c.Key, Tunes)).ThenBy(c => c.Key))
        {
            int take = Math.Min(n, Math.Max(0, CargoHoldCap - CrateCount));
            if (take > 0)
            {
                StowCrates(kind, take);
                stowed[kind] = take;
            }

            if (n > take)
            {
                sold[kind] = n - take;
            }
        }

        int cash = sold.Sum(s => s.Value * Cargo.AtOncePrice(s.Key, Tunes));
        if (cash > 0)
        {
            Ledger.Earn(Day, LedgerCategory.Sale, cash, FormattableString.Invariant($"cargo sold at once: {sold.Values.Sum()} crate(s)"));
        }

        var found = new List<PlaneInstance>();
        for (int i = 0; i < result.Prizes.Count; i++)
        {
            var prize = result.Prizes[i];
            if (prize.Kind == PrizeKind.Zeppelin)
            {
                _zeppelinPrizes.Add(new ZeppelinPrize(prize.Node, Math.Max(1, threat) * Tunes.ZeppelinPrizePerThreat));
            }
            else if (Cargo.FoundAirframe(Seed, Day, i, Tunes) is { } airframe)
            {
                var fit = stockFit?.Invoke(airframe);
                var build = Starter(airframe, 0, fit);
                build.Name = FreeName(fit is { Display.Length: > 0 } ? fit.Display : "Plane");
                var plane = new PlaneInstance(build);
                (HangarFull ? _foundPlanes : _planes).Add(plane);
                found.Add(plane);
            }
        }

        return new PrizeOutcome(stowed, sold, cash, found);
    }

    /// <summary>
    /// Replaces the salvage pool with <paramref name="result"/>'s wrecks (decisions 17 and 18). Only a
    /// met primary leaves any. Each enemy the gang downed over land yields its guns, engine and unfired
    /// rockets of the ids the shelf stocks. Each part is ruined at the tunes' chance (<c>salvage</c> stream, by day and down).
    /// A bailed one adds its airframe. <paramref name="threat"/> skulls and <paramref name="extraPicks"/> set the picks.
    /// </summary>
    internal void RollSalvage(SortieResult result, int threat, int extraPicks = 0)
    {
        EndSalvage();
        if (!result.PrimaryMet)
        {
            return;
        }

        var pool = new List<SalvageItem>();
        for (int i = 0; i < result.EnemyDowns.Count; i++)
        {
            var down = result.EnemyDowns[i];
            if (!down.ByGang || !down.OverLand)
            {
                continue;
            }

            // One draw per part at a fixed index, so one part's roll never moves another's.
            var dice = CareerDice.For(Seed, "salvage", Day, i);
            bool Whole(int draw) => dice.Unit(draw) >= Tunes.SalvageRuinChance;
            for (int slot = 0; slot < down.Guns.Count; slot++)
            {
                if (!down.Guns[slot].IsEmpty && Whole(slot))
                {
                    pool.Add(new SalvageItem(SalvageKind.Gun, down.Airframe, Gun: down.Guns[slot]));
                }
            }

            if (down.Engine != CustomPlaneDef.EngineNone && Whole(CustomPlaneDef.GunSlots))
            {
                pool.Add(new SalvageItem(SalvageKind.Engine, down.Airframe, Engine: down.Engine));
            }

            // Only rockets the shelf stocks are loot: an AI-only weapon such as the incendiary wep_04 fits no pylon.
            int draw = CustomPlaneDef.GunSlots + 1;
            foreach (var (id, n) in down.Rockets.Where(r => r.Value > 0 && Tunes.RocketPrices.ContainsKey(r.Key)).OrderBy(r => r.Key, StringComparer.Ordinal))
            {
                if (Whole(draw++))
                {
                    pool.Add(new SalvageItem(SalvageKind.Rockets, down.Airframe, Rocket: id, Rockets: n));
                }
            }

            if (down.Bailed)
            {
                pool.Add(new SalvageItem(SalvageKind.Airframe, down.Airframe));
            }
        }

        // Dearest first, so the page's capped list shows what is worth a pick.
        RestoreSalvage(pool.OrderByDescending(SalvageSalePrice), Tunes.SalvagePicks(threat) + Math.Max(0, extraPicks));
    }

    /// <summary>Rolls the starting crew from the seed: the captain, one pilot per plane past the
    /// captain's, and the tunes' ground crew. A version 1 save, which had no crew, gets it on load.</summary>
    internal void EnlistStartingCrew()
    {
        int n = 0;
        CrewMember Roll(CrewRole role) => CrewMember.Roll(role, CareerDice.For(Seed, "start-crew", n++), Tunes.StartingSkill, Tunes);
        Enlist(Roll(CrewRole.Captain));
        for (int i = 1; i < _planes.Count; i++)
        {
            Enlist(Roll(CrewRole.Pilot));
        }

        foreach (var role in Tunes.StartingGroundCrew)
        {
            Enlist(Roll(role));
        }
    }

    /// <summary>Rolls the injury of crashed <paramref name="report"/>'s flier on the career's <c>injury</c>
    /// stream, keyed by the day and the plane, by <see cref="InjuryOf"/>. An outcome the report
    /// carries from the down stands. A killed pilot leaves the crew, and a killed captain is badly hurt
    /// instead. Null when no captain or pilot flew the plane.</summary>
    internal CrewInjury? RollInjury(PlaneReport report)
    {
        var member = report.Pilot is { } id ? _crew.Find(c => c.Id == id) : null;
        if (member == null || member.IsGroundCrew)
        {
            return null;
        }

        var plane = _planes[report.Plane];
        bool heavy = HeavyDamage(report.ZoneDamage.Sum(), Enum.GetValues<ArmourZone>().Sum(plane.ZoneCapacity), Tunes);
        var dice = CareerDice.For(Seed, "injury", Day, report.Plane);
        // A roll the session made at the down stands; the days and the skill point are rolled here.
        var outcome = report.Injury ?? InjuryOf(dice.Unit(0), report.Bailed, heavy, member.Role == CrewRole.Captain, Tunes);
        if (outcome == InjuryOutcome.Killed && member.Role == CrewRole.Captain)
        {
            outcome = InjuryOutcome.BadlyHurt;
        }

        if (outcome == InjuryOutcome.Killed)
        {
            Dismiss(member.Id);
            ShakeCrew(-Tunes.MoraleDeath);
        }

        if (outcome is InjuryOutcome.Killed or InjuryOutcome.Unhurt)
        {
            return new CrewInjury(member, outcome, 0, null);
        }

        // The surgeon shortens the roll itself, so the debrief's days are the days out.
        var (min, max) = outcome == InjuryOutcome.Wounded ? Tunes.WoundedDays : Tunes.BadlyHurtDays;
        int surgeon = _crew.Where(c => c.Role == CrewRole.Surgeon).Select(c => c.Skill).DefaultIfEmpty(0).Max();
        int days = Math.Max(1, (int)Math.Round(dice.Range(1, min, max) * (1 - (Tunes.SurgeonCutPerSkill * surgeon)), MidpointRounding.AwayFromZero));
        member.Injury = outcome == InjuryOutcome.Wounded ? InjuryState.Wounded : InjuryState.BadlyHurt;
        member.InjuryDaysLeft = days;
        var rated = Enum.GetValues<PilotSkill>().Where(s => member.IsPilot && member[s] > 0).ToArray();
        if (outcome != InjuryOutcome.BadlyHurt || rated.Length == 0 || dice.Unit(2) >= Tunes.BadlyHurtSkillLossChance)
        {
            return new CrewInjury(member, outcome, days, null);
        }

        var skill = rated[dice.Range(3, 0, rated.Length - 1)];
        member[skill]--;
        return new CrewInjury(member, outcome, days, skill);
    }

    private static string Describe(AmmoLine line, int rounds) =>
        FormattableString.Invariant($"{rounds} x .{(line.Calibre + 3) * 10} {line.Kind}");

    private static string Describe(GunStock guns, int count) =>
        FormattableString.Invariant($"{count} x .{HangarEconomy.Calibre(guns.Calibre)} gun{(guns.Damaged ? ", damaged" : string.Empty)}");

    private static string Describe(EngineStock engine, int count) =>
        FormattableString.Invariant($"{count} x engine {engine.Id}, size {engine.Size}{(engine.Damaged ? ", damaged" : string.Empty)}");

    private static EngineStock? FittedEngine(PlaneInstance plane) =>
        plane.Build.Engine == CustomPlaneDef.EngineNone
            ? null
            : EngineStock.Of(plane.Build.Airframe, plane.Build.Engine, plane.DamagedParts.HasFlag(PlaneParts.Engine));

    private static (GunChoice Gun, bool Damaged) MountedGun(PlaneInstance plane, int slot)
    {
        var gun = plane.Build.Guns[slot];
        return (gun, !gun.IsEmpty && plane.DamagedParts.HasFlag(PlaneInstance.GunPart(slot)));
    }

    private static int Barrels(GunChoice gun) => gun.IsEmpty ? 0 : gun.Twin ? 2 : 1;

    private static PlaneParts Mark(PlaneParts parts, PlaneParts part, bool damaged) => damaged ? parts | part : parts & ~part;

    private static int Presses(PlaneInstance plane, ArmourZone zone) => plane.ZoneCapacity(zone) / HangarEconomy.ArmourUnitsPerStep;

    private static void SetPresses(CustomPlaneDef build, ArmourZone zone, int presses)
    {
        switch (zone)
        {
            case ArmourZone.Nose: build.ArmourNose = presses; break;
            case ArmourZone.Tail: build.ArmourTail = presses; break;
            case ArmourZone.LeftWing: build.ArmourLeftWing = presses; break;
            default: build.ArmourRightWing = presses; break;
        }
    }

    // Barrels of stock slot could mount: the hold's, plus its own when it already mounts that stock.
    private int BarrelsFor(PlaneInstance plane, int slot, GunStock stock)
    {
        var (gun, damaged) = MountedGun(plane, slot);
        return Hold.GunsOf(stock) + (gun.Calibre == stock.Calibre && damaged == stock.Damaged ? Barrels(gun) : 0);
    }

    // A hangar change tried on a copy of the build first. It is refused when it would leave the plane
    // over capacity and heavier than now (the hangar's purchase gate), or when cash cannot cover it.
    // Otherwise it is paid and made. Career planes are stock airframes, so no mod is priced.
    private bool Refit(PlaneInstance plane, Action<CustomPlaneDef> change, int cost)
    {
        var after = CustomPlaneStore.Deserialize(CustomPlaneStore.Serialize(plane.Build))!;
        change(after);
        var bill = HangarEconomy.Price(after, null);
        FitRefusal = bill.Total.Weight > bill.Capacity && bill.Total.Weight > HangarEconomy.Price(plane.Build, null).Total.Weight
            ? "The plane would be overweight"
            : cost > 0 && !Pay(LedgerCategory.Fitting, cost, plane.Build.Name) ? "Not enough cash"
            : null;
        if (FitRefusal != null)
        {
            return false;
        }

        change(plane.Build);
        return true;
    }

    // Every purchase the captain makes; a finished career buys nothing.
    private bool Pay(LedgerCategory category, int amount, string note) => !Finished && Ledger.TrySpend(Day, category, amount, note);

    // A new plane's name: its type and the lowest number no plane of the gang, or found waiting, carries.
    private string FreeName(string type) => Enumerable.Range(1, _planes.Count + _foundPlanes.Count + 1)
        .Select(n => FormattableString.Invariant($"{type} {n}")).First(n => _planes.Concat(_foundPlanes).All(p => p.Build.Name != n));

    // Adds n crates of kind, or takes them when negative; a kind at zero leaves the list.
    private void StowCrates(GoodsKind kind, int n)
    {
        int left = _cargo.GetValueOrDefault(kind) + n;
        if (left > 0)
        {
            _cargo[kind] = left;
        }
        else
        {
            _cargo.Remove(kind);
        }
    }

    // A plane's sale, the gang's or a found one. Its engine and guns go into the hold as they were,
    // and the airframe sells at SellPrice of its bare value.
    private void SellOff(PlaneInstance plane)
    {
        int price = SellPrice(plane.BareValue);
        for (int slot = 0; slot < CustomPlaneDef.GunSlots; slot++)
        {
            Hold.AddGun(plane.Build.Guns[slot], plane.DamagedParts.HasFlag(PlaneInstance.GunPart(slot)));
        }

        if (plane.Build.Engine != CustomPlaneDef.EngineNone)
        {
            Hold.AddEngines(EngineStock.Of(plane.Build.Airframe, plane.Build.Engine, plane.DamagedParts.HasFlag(PlaneParts.Engine)), 1);
        }

        Unqueue(plane);
        _planes.Remove(plane);
        Ledger.Earn(Day, LedgerCategory.Sale, price, plane.Build.Name);
    }

    private T ModuleValue<T>(IReadOnlyList<T> row, ZeppelinModule module) => CareerTunes.AtLevel(row, Zeppelin.Level(module));

    // The shipyard takes one job at a time, only at a shipyard port, and only one cash covers.
    private string? YardRefusal(int cost) =>
        Finished ? "The career is over"
        : !Moored.Shipyard ? "No shipyard at this port"
        : Zeppelin.InYard ? "The shipyard is already at work"
        : !Ledger.CanAfford(cost) ? "Not enough cash"
        : null;

    // Away from port the shipyard holds its work and the queue runs at the trip's rate. A finished career's calendar stops.
    private void AdvanceDays(int days, bool inPort)
    {
        for (int i = 0; i < days && !Finished; i++)
        {
            Day++;
            foreach (var port in _ports)
            {
                port.Board.Refresh(port.Seed, Day, Tunes, Standing, Fame, Rivals.HeldAt(port.Port.Id, Day));
            }

            foreach (var member in _crew.Where(c => c.InjuryDaysLeft > 0))
            {
                if (--member.InjuryDaysLeft == 0)
                {
                    member.Injury = InjuryState.None;
                }
            }

            if (inPort)
            {
                WorkShipyard();
            }

            WorkShop(WorkHoursPerDay(inPort));
            DaysAway += inPort ? 0 : 1;
            if (Day % CareerTunes.DaysPerWeek == 0)
            {
                Payday();
                PayTheLaw(inPort);
                if (HuntOn)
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

    // One day of the shipyard's work; on its last the level rises or the cells are mended.
    private void WorkShipyard()
    {
        if (Zeppelin.Work is not { } work)
        {
            return;
        }

        Zeppelin.Work = work.DaysLeft > 1 ? work with { DaysLeft = work.DaysLeft - 1 } : null;
        if (Zeppelin.Work != null)
        {
            return;
        }

        if (work.Repair)
        {
            Zeppelin.GasCellsWrecked = false;
        }
        else
        {
            Zeppelin.SetLevel(work.Module, Zeppelin.Level(work.Module) + 1);
        }
    }

    private void Payday()
    {
        bool wagesMet = Ledger.CanAfford(WageBill);
        Ledger.Charge(Day, LedgerCategory.Wages, WageBill);
        Ledger.Charge(Day, LedgerCategory.Upkeep, WeeklyUpkeep);
        WeighDebt(Ledger.ServiceDebt(Day, Tunes));
        WeighWeek(wagesMet);
        foreach (var port in _ports)
        {
            port.Shelf.Restock(port.Seed, Week, Tunes, Tunes.StandingStockFactors[Standing.TierOf(port.Port.Nation, Tunes)]);
            port.Recruits.Restock(port.Seed, Week, Tunes, HeatRules.RecruitLift(Fame, Tunes));
        }

        RollBrokers();
        Rivals.Tick(Week, Day, _ports, Tunes);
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
            PendingDefence = Moored;
            PendingDefenceKind = kind;
        }
    }

    // The payday's heat. A lawful port moored at charges its fee on the week's heat, then a quiet
    // week cools it. A trip's payday is spent away, so no port charges.
    private void PayTheLaw(bool inPort)
    {
        if (inPort)
        {
            Ledger.Charge(Day, LedgerCategory.LawFee, LawFee, "the law looks away at " + Moored.Name);
        }

        Heat = HeatThisWeek ? Heat : Math.Max(0, Heat - Tunes.HeatDecayPerWeek);
        HeatRegion = Heat > 0 ? HeatRegion : null;
        HeatThisWeek = false;
    }

    // A flown contract's heat, kept within the scale, and its fame. Only a gain marks the week and the region.
    private void WeighHeat(Contract contract, SortieResult result)
    {
        Fame += HeatRules.FameOf(contract, result, Tunes);
        AddHeat(Math.Max(0, HeatRules.GainOf(contract, result, Tunes, Factions.Shipped)));
    }

    // Moves heat within the scale. A gain marks the week and the region; heat at 0 forgets the region.
    private void AddHeat(int delta)
    {
        if (delta == 0)
        {
            return;
        }

        Heat = Math.Clamp(Heat + delta, 0, HeatRules.Max);
        HeatRegion = delta > 0 ? Moored.Region : Heat > 0 ? HeatRegion : null;
        HeatThisWeek |= delta > 0;
    }

    // Moves an active rival gang's grudge by delta; a gang no longer active moves nothing.
    private void GrudgeOf(string gang, int delta)
    {
        if (Rivals.Of(gang) is { } rival)
        {
            rival.Grudge += delta;
        }
    }

    // Takes captive index out of the brig, or null for no such captive.
    private Captive? TakeCaptive(int index)
    {
        if (index < 0 || index >= _captives.Count)
        {
            return null;
        }

        var captive = _captives[index];
        _captives.RemoveAt(index);
        return captive;
    }

    // The roster entry of a captured rival ace still held captive, or null.
    private RosterAce? CapturedAce(Captive captive) =>
        captive.Ace is { } id && Rivals.Ace(id) is { State: AceState.Captive } ace ? ace : null;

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

    // Each port's restock rolls whether a broker is there this week.
    private void RollBrokers()
    {
        _brokers.Clear();
        _brokers.UnionWith(_ports.Where(p => RollsBroker(p.Seed, Week, Tunes)).Select(p => p.Port.Id));
    }

    // Moves every member's morale but the captain's by delta.
    private void ShakeCrew(int delta)
    {
        foreach (var member in _crew.Where(c => c.Role != CrewRole.Captain))
        {
            member.Morale += delta;
        }
    }

    // The payday's morale: the wage met or not, the week in port and the well-kept zeppelin. Then each
    // member's traitor roll on the traitor stream by week and id, and the signed Articles take effect.
    private void WeighWeek(bool wagesMet)
    {
        int kept = (Zeppelin.GasCellsWrecked ? 0 : Tunes.MoraleWellKept)
            + (Tunes.MoralePerQuartersLevel * (Zeppelin.Level(ZeppelinModule.CrewQuarters) - 1));
        int rest = DaysAway == 0 ? Tunes.MoraleWeekInPort : 0;
        foreach (var member in _crew.Where(c => c.Role != CrewRole.Captain))
        {
            int pay = Articles.WageOf(member, ArticlesMode, Tunes) == 0 ? 0 : wagesMet ? Tunes.MoralePayMet : -Tunes.MoraleUnpaid;
            member.Morale += pay + rest + kept;
            member.Traitor |= CareerDice.For(Seed, "traitor", Week, member.Id).Unit(0) < Articles.TraitorChance(member, Tunes);
        }

        DaysAway = 0;
        ArticlesMode = ArticlesSigned ?? ArticlesMode;
        ArticlesSigned = null;
    }

    // A sortie's morale and the crew's shares of its pay. A met primary heartens everyone. A flown job
    // against a Loyal hand's code costs them, and a share paid counts as pay met.
    private void WeighSortie(Contract contract, bool won, int pay)
    {
        if (PayShares(pay, FormattableString.Invariant($"of contract {contract.Id}")) > 0)
        {
            foreach (var member in _crew.Where(c => Articles.ShareOf(c, ArticlesMode, Tunes) > 0))
            {
                member.Morale += Tunes.MoralePayMet;
            }
        }

        ShakeCrew(won ? Tunes.MoraleWin : 0);
        foreach (var member in _crew.Where(c => Articles.BreaksCode(c, contract.Job, Tunes)))
        {
            member.Morale -= Tunes.MoraleCodeBroken;
        }
    }

    // The crew's shares of a payment under the Articles in force, charged as one Shares line; the total paid.
    private int PayShares(int amount, string note)
    {
        int total = (int)Math.Round(amount * _crew.Sum(c => Articles.ShareOf(c, ArticlesMode, Tunes)), MidpointRounding.AwayFromZero);
        Ledger.Charge(Day, LedgerCategory.Shares, total, "crew shares " + note);
        return Math.Max(0, total);
    }

    // On arrival: a long trip costs morale, then whoever is below the leave line goes, a ledger note each.
    private void ArriveCrew(int tripDays)
    {
        ShakeCrew(tripDays > Tunes.LongTripDays ? -Tunes.MoraleLongTrip : 0);
        foreach (var member in _crew.Where(c => Articles.Leaves(c, Tunes)).ToList())
        {
            Dismiss(member.Id);
            Ledger.Earn(Day, LedgerCategory.Wages, 0, FormattableString.Invariant($"{member.Name} left the crew at {Moored.Name}"));
        }
    }

    // A hold sale of count parts, marked of them salvage-marked.
    private int SalePrice(int catalogue, bool damaged, int count, int marked) =>
        (marked * SellPrice(catalogue, damaged, salvaged: true)) + ((count - marked) * SellPrice(catalogue, damaged));

    // The best fit quartermaster's skill, 0 without one, when the catalogue prices stand (decision 25).
    private int QuartermasterSkill() => BestFitSkill(CrewRole.Quartermaster);

    // The highest skill among the fit members of a ground role, 0 when none is aboard and fit.
    private int BestFitSkill(CrewRole role) =>
        _crew.Where(c => c.Role == role && c.IsFit).Select(c => c.Skill).DefaultIfEmpty(0).Max();

    // A repair the yard prices at yardCost, in-house at the tunes' share. A plane whose last pilot is
    // still aboard and Careful pays less again.
    private int RepairPrice(PlaneInstance plane, int yardCost, bool inHouse)
    {
        bool careful = LastPairing.TryGetValue(plane.Build.Name, out int id) && _crew.Find(c => c.Id == id) is { } pilot
            && pilot.Traits.HasFlag(PilotTraits.Careful);
        double share = (inHouse ? Tunes.InHouseRepairShare : 1.0) * (careful ? Tunes.CarefulRepairShare : 1.0);
        return (int)Math.Round(yardCost * share, MidpointRounding.AwayFromZero);
    }

    // The work queue's quote for every plane the sortie flew, at the current pairing.
    private int RepairQuoteOf(SortieResult result) => result.Planes.Sum(r => ShopQuote(r.Plane).Cost);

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

    // Takes the plane's job out of the queue: a sale's, or a dropped repair with no refit queued.
    private bool Unqueue(PlaneInstance plane)
    {
        plane.InShop = false;
        int at = ShopIndex(plane);
        if (at < 0)
        {
            return false;
        }

        _shop.RemoveAt(at);
        return true;
    }

    // Adds refit hours to the plane's job, or queues a new refit-only job at the end.
    private void AddRefit(PlaneInstance plane, int hours)
    {
        if (hours <= 0)
        {
            return;
        }

        int at = ShopIndex(plane);
        if (at >= 0)
        {
            _shop[at] = _shop[at] with { Refit = _shop[at].Refit + hours };
            return;
        }

        _shop.Add(new ShopJob(plane.Build.Name, 0, hours, Repair: false));
        plane.InShop = true;
    }

    private int ShopIndex(PlaneInstance plane) => _shop.FindIndex(j => j.Plane == plane.Build.Name);

    // The fixes a job works: the plane's repair when it was queued for one, else none.
    private IReadOnlyList<RepairFix> JobFixes(ShopJob job, PlaneInstance? plane) =>
        job.Repair && plane != null ? plane.Fixes(Tunes) : Array.Empty<RepairFix>();

    private int JobHours(ShopJob job, PlaneInstance? plane) => JobFixes(job, plane).Sum(f => f.Hours) + job.Refit;

    // One day's hours down the queue. The front plane's fixes are done in order, each charged as a
    // bill, then its refit; an unfinished one keeps its hours. A plane with nothing left leaves.
    private void WorkShop(int hours)
    {
        while (_shop.Count > 0)
        {
            var job = _shop[0];
            var plane = _planes.Find(p => p.Build.Name == job.Plane);
            var fixes = JobFixes(job, plane);
            if (fixes.Count == 0 && (job.Refit == 0 || (plane == null && job.Plane != GasCellsJob)))
            {
                _shop.RemoveAt(0);
                if (plane != null)
                {
                    plane.InShop = false;
                }
                else if (job.Plane == GasCellsJob && job.Refit == 0)
                {
                    Zeppelin.GasCellsWrecked = false;
                    Ledger.Charge(Day, LedgerCategory.Repair, (int)Math.Round(Tunes.GasCellsRepairCost * Tunes.InHouseRepairShare, MidpointRounding.AwayFromZero), GasCellsJob);
                }

                continue;
            }

            int need = (fixes.Count > 0 ? fixes[0].Hours : job.Refit) - job.Worked;
            if (hours < need)
            {
                _shop[0] = job with { Worked = job.Worked + hours };
                return;
            }

            hours -= need;
            if (fixes.Count == 0)
            {
                _shop[0] = job with { Worked = 0, Refit = 0 };
                continue;
            }

            var fix = fixes[0];
            _shop[0] = job with { Worked = 0 };
            plane!.Mend(fix);
            Ledger.Charge(Day, LedgerCategory.Repair, RepairPrice(plane, fix.Cost, MechanicAboard), plane.Build.Name);
        }
    }

    // Each traitor mechanic may damage a sound gun of a plane that can fly, unless the radio operator catches them.
    // The roll is on the "sabotage" stream by the day, the contract and the member.
    private void Sabotage(Contract contract)
    {
        foreach (var mechanic in _crew.Where(c => c.Traitor && c.Role == CrewRole.Mechanic))
        {
            var dice = CareerDice.For(Seed, "sabotage", Day, contract.Id, mechanic.Id);
            var guns = _planes.Where(p => p.CanFly)
                .SelectMany(p => Enumerable.Range(0, CustomPlaneDef.GunSlots)
                    .Where(s => p.Build.Guns[s].Calibre != null && !p.DamagedParts.HasFlag(PlaneInstance.GunPart(s)))
                    .Select(s => (Plane: p, Slot: s)))
                .ToList();
            if (guns.Count == 0 || dice.Unit(0) >= Tunes.SabotageChance || Caught(mechanic, dice.Unit(1)))
            {
                continue;
            }

            var (plane, slot) = guns[dice.Range(2, 0, guns.Count - 1)];
            plane.DamagedParts |= PlaneInstance.GunPart(slot);
        }
    }

    // Whether a traitor among the ground crew tips raiders off to this trip, unless the radio operator catches them.
    // Each rolls on the "tipoff" stream by the day and the member.
    private bool TippedOff()
    {
        bool tipped = false;
        foreach (var hand in _crew.Where(c => c.Traitor && c.IsGroundCrew))
        {
            var dice = CareerDice.For(Seed, "tipoff", Day, hand.Id);
            tipped |= dice.Unit(0) < Tunes.TipOffChance && !Caught(hand, dice.Unit(1));
        }

        return tipped;
    }

    // The best fit radio operator who is no traitor catches a traitor's act at RadioCatchPerSkill a skill point.
    // The act fails, and the captain answers A6's traitor-suspicion event over the culprit unless another event waits.
    private bool Caught(CrewMember traitor, double roll)
    {
        int skill = _crew.Where(c => c.Role == CrewRole.RadioOperator && c.IsFit && !c.Traitor).Select(c => c.Skill).DefaultIfEmpty(0).Max();
        if (roll >= skill * Tunes.RadioCatchPerSkill)
        {
            return false;
        }

        PendingEvent ??= new PendingEvent(CareerEvents.TraitorSuspected, Day, traitor.Id);
        return true;
    }

    // The wingman who turned in flight leaves the crew. Shot down, the plane is already a wreck in the
    // hangar: the traitor dies, or bailed out goes to the brig while it has room. Still up, they fly off with
    // the plane, which leaves the gang, and join the paying rival's roster with a grudge.
    private TraitorOutcome? SettleTraitor(SortieResult result, int threat)
    {
        if (result.Turned is not { } id || _crew.Find(c => c.Id == id) is not { } traitor
            || result.Planes.FirstOrDefault(r => r.Pilot == id) is not { } report)
        {
            return null;
        }

        Dismiss(id);
        if (report.Crashed && !report.Bailed)
        {
            return new TraitorOutcome(traitor, AceFate.Killed);
        }

        var rival = PayingRival(traitor);
        if (report.Crashed)
        {
            if (_captives.Count >= BrigCap)
            {
                return new TraitorOutcome(traitor, AceFate.Escaped);
            }

            ulong seed = CareerDice.For(Seed, Captive.Stream, Day, -2, id).Next(0);
            _captives.Add(new Captive(seed, CaptiveRank.Pilot, Tunes.CaptivePilotRansom * Math.Max(1, threat), AceName: traitor.Name, Faction: rival?.Faction));
            return new TraitorOutcome(traitor, AceFate.Captured);
        }

        var plane = _planes[report.Plane];
        if (rival != null)
        {
            Rivals.Join(traitor, rival.Faction, plane.Build.Airframe);
        }

        Unqueue(plane);
        _planes.Remove(plane);
        return new TraitorOutcome(traitor, AceFate.Escaped, rival?.Faction);
    }

    // The rival who paid a traitor: the one bearing the deepest grudge, else one drawn by the member's id.
    private Rival? PayingRival(CrewMember traitor) =>
        Rivals.All.Where(r => r.Grudge > 0).OrderByDescending(r => r.Grudge).FirstOrDefault()
        ?? (Rivals.All.Count == 0 ? null : Rivals.All[CareerDice.For(Seed, "traitor-rival", traitor.Id).Range(0, 0, Rivals.All.Count - 1)]);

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
        var free = Enumerable.Range(0, _planes.Count).Where(i => _planes[i].CanFly).OrderBy(i => Flew(i, Captain.Id) ? 0 : 1).ToList();
        foreach (var member in EventSortieCrew.Select(id => _crew.Find(c => c.Id == id)).OfType<CrewMember>().Where(c => c.IsFit))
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

            Dismiss(member.Id);
            if (!report.Downed)
            {
                Unqueue(plane);
                _planes.Remove(plane);
                fates.Add(new TraitorOutcome(member, AceFate.Escaped));
            }
            else if (report.Bailed && _captives.Count < BrigCap)
            {
                ulong seed = CareerDice.For(Seed, Captive.Stream, Day, -3, member.Id).Next(0);
                _captives.Add(new Captive(seed, CaptiveRank.Pilot, Tunes.CaptivePilotRansom * Math.Max(1, contract.Threat), AceName: member.Name));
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
