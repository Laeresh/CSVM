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

    /// <summary>An event waits for the captain's answer (<see cref="Jobs.PendingEvent"/>) before any day passes.</summary>
    Event,

    /// <summary>The next Legends act's warning is due (<see cref="Legends.Warned"/>).</summary>
    LegendsWarning,

    /// <summary>The next Legends act's day: moored in its region it starts, otherwise it is skipped.</summary>
    LegendsAct,
}

/// <summary>Who attacks in a pending base defence (<see cref="Jobs.PendingDefenceKind"/>). The save names it.</summary>
public enum DefenceKind
{
    /// <summary>Raiders who ambushed a trip, at the port it moored at.</summary>
    Ambush,

    /// <summary>The moneylender's collectors at the mooring, after a second missed instalment (living-sky decision 11).</summary>
    Collectors,

    /// <summary>The law's hunt at the mooring while <see cref="Notoriety.HuntOn"/>; B15 flies its navy hull and ace.</summary>
    Hunt,

    /// <summary>Raiders who ambushed a trip across open water (<see cref="CareerTravel.Crossing"/>), met on the way over an
    /// open-sea world with no zeppelin (C21). It seeds its contract on the ambush's own stream.</summary>
    Crossing,

    /// <summary>Raiders who ambushed a trip into a region with a generated biome (<see cref="CareerPorts.BiomeOf"/>). They are met
    /// on the way over that biome's world with no zeppelin (C22). It seeds its contract on the ambush's own stream.</summary>
    Overland,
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
    private readonly List<PlaneInstance> _planes = new();
    private Rivals _rivals = new(0, Factions.None, AceNames.None);

    private CareerState(string name, ulong seed, Ledger ledger)
    {
        Name = name;
        Seed = seed;
        Ledger = ledger;
        People = new Casting(this);
        Voyage = new Voyage(this, seed);
        Zeppelin = new Zeppelin(this);
        Notoriety = new Notoriety(this);
        Workshop = new Workshop(this);
        Market = new Market(this);
        Broker = new Broker(this);
        Spoils = new Spoils(this);
        Hands = new Hands(this);
        Jobs = new Jobs(this);
        Legends = new Legends(this);
        Marque = new Marque(this);
        Service = new Service(this);
        Standing.Moved = f =>
        {
            Rivals.Review(f, Standing.TierOf(f, Tunes) == Standing.Hated, Tunes);
            Marque.Review(f);
        };
    }

    public string Name { get; }

    /// <summary>The seed every career draw derives from, fixed for the career's life.</summary>
    public ulong Seed { get; }

    /// <summary>Days since the career began; day 0 is the first.</summary>
    public int Day { get; private set; }

    /// <summary>The economy numbers, <see cref="CareerTunes.For"/> the <see cref="Options"/>. Not saved: a loaded career
    /// re-derives them from the current tunes.</summary>
    public CareerTunes Tunes { get; private set; } = CareerTunes.Default;

    /// <summary>The options the career was started with, saved with it.</summary>
    public CareerOptions Options { get; private set; } = CareerOptions.Default;

    public Ledger Ledger { get; }

    public IReadOnlyList<PlaneInstance> Planes => _planes;

    /// <summary>The weekly upkeep of every plane aboard (<see cref="CareerTunes.UpkeepOf"/>), which each payday charges.</summary>
    public int PlaneUpkeep => _planes.Sum(Tunes.UpkeepOf);

    /// <summary>The crew: the roster and the captain, the wages and the Articles, morale, injury and the traitors.</summary>
    public Hands Hands { get; }

    public Hold Hold { get; } = new();

    /// <summary>The ports and the mooring: each port's shelf, recruits and board, and the trip between them.</summary>
    public Voyage Voyage { get; }

    /// <summary>The port's trade: the prices, the brokers, and every purchase and sale.</summary>
    public Market Market { get; }

    /// <summary>The broker as a dealer: the week's deals, the search requests on their way and the radio's reports.</summary>
    public Broker Broker { get; }

    /// <summary>What sorties bring home: the salvage pool, the crates, found planes, captured zeppelins and the brig.</summary>
    public Spoils Spoils { get; }

    /// <summary>Whether the career is over: the collectors won with the hull down (living-sky decision 4), or the captain was
    /// killed (<see cref="CaptainKilled"/>). The save stays, read as finished; every action that passes time, spends, hires
    /// or takes a contract is refused. The setter is the store's seam.</summary>
    public bool Finished { get; internal set; }

    /// <summary>Whether the career ended with its captain killed under Ironman (phase 6 decision 19) rather than by the
    /// collectors. The setter is the store's seam.</summary>
    public bool CaptainKilled { get; internal set; }

    /// <summary>The gang's work: the contract taken and its negotiation, the pending events and base defences, the event sorties.</summary>
    public Jobs Jobs { get; }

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

    /// <summary>The work queue and the hangar's fitting: every repair and refit, and the parts moved between hold and plane.</summary>
    public Workshop Workshop { get; }

    /// <summary>The gang's zeppelin: its module levels, the shipyard's work and the gas cells' state.</summary>
    public Zeppelin Zeppelin { get; }

    /// <summary>Whether the hangar deck is full. A save over the cap keeps every plane, and a sale still works.</summary>
    public bool HangarFull => _planes.Count >= Zeppelin.HangarDeckCap;

    /// <summary>The gang's standing with every faction, which the store saves.</summary>
    public Standing Standing { get; } = new();

    /// <summary>The active rival gangs and their aces' roster, rolled at the start and simulated each payday. A security
    /// company or nation joins while its standing is hated (<see cref="Rivals.Review"/>). The setter is the store's seam.</summary>
    public Rivals Rivals
    {
        get => _rivals;
        internal set => (_rivals, value.People) = (value, People);
    }

    /// <summary>The player's own people in this career: who has been in it, and who comes next.</summary>
    public Casting People { get; }

    /// <summary>The captain the player made (<see cref="MakeCaptain"/>), or null while the captain is the one rolled.</summary>
    public OwnCaptain? OwnCaptain { get; private set; }

    /// <summary>The gang's heat and fame, the law's lines and fee.</summary>
    public Notoriety Notoriety { get; }

    /// <summary>The letter of marque: the nation it is held from, its bounties and its prize court.</summary>
    public Marque Marque { get; }

    /// <summary>The gang's militia service.</summary>
    public Service Service { get; }

    /// <summary>The Legends acts on the calendar: each act's day and outcome, the running act's next mission, and what it holds.</summary>
    public Legends Legends { get; }

    /// <summary>A new career. <paramref name="starters"/> are the starting planes' builds, which
    /// the caller makes from <see cref="SortieTunes.StartingAirframes"/> and the stock loadouts.
    /// Each starts with <see cref="CareerTunes.StartingWear"/> of every zone lost. The starting crew
    /// is rolled from the seed. It runs on <paramref name="tunes"/> for <paramref name="options"/>, moored at the
    /// region's start port with the position's heat and standing (<see cref="StartAt"/>). Its aces and recruits are cast
    /// from <paramref name="people"/>, the launch's when null.</summary>
    public static CareerState New(string name, ulong seed, IEnumerable<CustomPlaneDef> starters, CareerTunes? tunes = null, CareerOptions? options = null, ModPeople? people = null)
    {
        ArgumentNullException.ThrowIfNull(starters);
        options ??= CareerOptions.Default;
        tunes = (tunes ?? CareerTunes.Default).For(options);
        var state = new CareerState(name, seed, new Ledger(tunes.StartingCash, tunes.StartingDebt)) { Tunes = tunes, Options = options };
        state.People.Installed = people ?? ModPeople.Current;
        state.StartAt();
        state.Legends.Lay();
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

        // Rolled before the boards, whose targets favour the rivals homed in each port's region.
        state.Rivals = Rivals.Roll(seed, Factions.Shipped, AceNames.Shipped, tunes, state.People);
        foreach (var port in state.Voyage.Ports)
        {
            port.Shelf.Restock(port.Seed, 0, tunes, cheap: port.Port.Cheap);
            port.Recruits.Restock(port.Seed, 0, tunes);
            port.Board.Refresh(port.Seed, 0, tunes, state.Standing, rivals: state.Rivals);
        }

        state.People.CastRecruits();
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

    /// <summary>A bare plane of <paramref name="airframe"/> as salvage yields it: no engine, no guns,
    /// no armour and no hardpoints. It wears stock paint, as a fresh hangar build
    /// does, and cannot fly until the hangar fits an engine.</summary>
    public static CustomPlaneDef Bare(int airframe, string name)
    {
        var def = new CustomPlaneDef { Name = name, Airframe = airframe, Engine = CustomPlaneDef.EngineNone };
        def.LoadPatternDefaults(CustomPlaneDef.StockPattern);
        return def;
    }

    /// <summary>The shipped photos the crew wears, which the captain takes none of.</summary>
    public HashSet<string> WornPhotos() => Hands.Crew.Select(c => c.File?.Photo).OfType<string>().ToHashSet();

    /// <summary>Makes the captain <paramref name="captain"/>, whose name every page and the radio then use. Given
    /// <paramref name="stats"/> are the captain's first ones (<see cref="Hands.SettleCaptain"/>).
    /// ⚠ Never skip the captain's own roll for it (<see cref="Hands.EnlistStartingCrew"/>): every starting pilot of the seed would change.</summary>
    public void MakeCaptain(OwnCaptain captain, IReadOnlyList<int>? stats = null)
    {
        ArgumentNullException.ThrowIfNull(captain);
        OwnCaptain = captain;
        Hands.Captain.Name = captain.Name;
        if (stats != null)
        {
            Hands.SettleCaptain(stats);
        }
    }

    /// <summary>Gives every hand on show the personnel file they keep (<see cref="CrewFiles"/>): the crew but the captain,
    /// the moored port's recruits and the captives. One with a file keeps it. A photo or a note is shared only
    /// once its list is used up, over every port's recruits.
    /// ⚠ Never call it for a followed career: a guest shows the host's files and draws none.</summary>
    public void FileHands(CrewFiles? files = null)
    {
        files ??= CrewFiles.Shipped;
        if (files == CrewFiles.None)
        {
            return;
        }

        var inUse = Hands.Crew.Concat(Voyage.Ports.SelectMany(p => p.Recruits.Candidates))
            .Concat(Spoils.Captives.Select(c => c.Recruit(Spoils.CapturedAce(c), AceNames.Shipped, Tunes)))
            .SelectMany(m => m.File is { } file ? files.Taken(file, m.Role) : [])
            .Concat(OwnCaptain is { Picture: null, Photo: { } photo } ? new[] { photo } : []).ToHashSet();
        foreach (var hand in Hands.Crew.Where(c => c.Role != CrewRole.Captain).Concat(Voyage.Recruits.Candidates))
        {
            hand.File = FileOf(hand);
        }

        Spoils.FileCaptives(FileOf);

        PersonnelFile FileOf(CrewMember hand)
        {
            // A captain changed later may take the face of somebody ashore, who gets another.
            if (OwnCaptain is { Picture: null, Photo: { } worn } && hand.File?.Photo == worn && !Hands.Crew.Contains(hand))
            {
                hand.File = hand.File with { Photo = null };
            }

            var file = files.For(Seed, hand, inUse);
            inUse.UnionWith(files.Taken(file, hand.Role));
            return file;
        }
    }

    /// <summary>Passes <paramref name="days"/> days in port. Each day refreshes every port's board and
    /// works the queue. It brings each hurt member and the shipyard's work a day nearer done. Each
    /// payday charges wages, upkeep, the debt and the food the hold lacks, then restocks every port's shelf and recruit pool.
    /// No day passes while an event waits for its answer.</summary>
    public void AdvanceDays(int days)
    {
        if (Jobs.PendingEvent == null)
        {
            AdvanceDays(days, inPort: true);
        }
    }

    /// <summary>
    /// Travels to <paramref name="portId"/>: pays <see cref="Voyage.TripQuote"/>'s fuel under <see cref="LedgerCategory.Fuel"/>,
    /// passes its days through <see cref="AdvanceDays"/> with the queue at the trip's rate, and moors there. An ambush rolled at
    /// departure sets <see cref="Jobs.PendingDefence"/> and holds the trip (<see cref="Voyage.Held"/>) until <see cref="ContinueTravel"/>.
    /// Without one it rolls the trip's event on mooring, then the arrival's. Refused, changing nothing, for any refusal.
    /// </summary>
    public Trip Travel(string portId)
    {
        var trip = Voyage.TripQuote(portId);
        if (trip.Refusal != null)
        {
            return trip;
        }

        var (from, to) = (Voyage.Moored, CareerPorts.Of(portId)!);
        var met = CareerTravel.Crossing(from, to) ? DefenceKind.Crossing : CareerPorts.BiomeOf(to.Region) != null ? DefenceKind.Overland : DefenceKind.Ambush;
        double tipped = Hands.TippedOff() ? Tunes.Crew.TipOffAmbushRise : 0;
        bool ambush = Voyage.Ambushes(to, tipped);
        Pay(LedgerCategory.Fuel, trip.Fuel, "to " + to.Name);
        AdvanceDays(trip.Days, inPort: false);
        Voyage.MoorAt(to.Id);
        Broker.PostJobs();
        Service.PostOrder();
        Legends.Open();

        // A defence a payday on the trip raised follows the zeppelin to its mooring; an ambush takes its place.
        // During an act the ambush waits for its end, and the trip rolls no event, as with any ambush. A held one comes due
        // at the mooring, so it holds as a plain ambush even on a crossing or over a generated region.
        bool raiders = ambush && !Legends.Hold(DefenceKind.Ambush);
        Jobs.PendingDefence = raiders || Jobs.PendingDefence != null ? to : null;
        Jobs.PendingDefenceKind = raiders ? met : Jobs.PendingDefenceKind;
        Hands.ArriveCrew(trip.Days);
        if (!ambush)
        {
            Jobs.RollEvent(EventTrigger.Trip);
            Jobs.RollEvent(EventTrigger.Arrival);
        }

        trip = trip with { Ambush = raiders };
        Voyage.Held = raiders ? (from, trip) : null;
        return trip;
    }

    /// <summary>CONTINUE TRAVEL: lands the trip its raiders held (<see cref="Voyage.Held"/>) once their fight is over, won,
    /// lost or conceded. The days, fuel and mooring were the trip's at departure, so nothing else changes. False, changing
    /// nothing, with no trip held or the raiders still waiting.</summary>
    public bool ContinueTravel()
    {
        if (Voyage.Held == null || Jobs.PendingDefence != null)
        {
            return false;
        }

        Voyage.Held = null;
        return true;
    }

    /// <summary>The first thing that happens as days pass, a tie going in <see cref="CareerEventKind"/>'s
    /// order. A plane or the gas cells leave the queue, at the rate moored here. The captain is fit
    /// again. Payday also restocks the port. The shipyard's work is done, or the next Legends act's warning or day comes.
    /// A pending base defence comes first, then a pending event, each in no days, so the skip passes none.</summary>
    public CareerEvent NextEvent()
    {
        if (Jobs.PendingDefence != null)
        {
            return new CareerEvent(CareerEventKind.BaseDefence, 0);
        }

        if (Jobs.PendingEvent != null)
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

        if (Legends.NextStop() is { } legends)
        {
            events.Add(legends);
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

    /// <summary>Settles rival ace <paramref name="aceId"/> after a sortie of <paramref name="threat"/> skulls. Downed,
    /// its gang is beaten and its grudge rises by <see cref="HeatTunes.RivalGrudgePerAce"/>. Bailed out with room in
    /// the brig, it is captured and keeps its roster id; not bailed out, it is killed. Alive at the end, or bailed out
    /// with the brig full, it escapes (<see cref="Rivals.Escape"/>). Null for no such active ace.</summary>
    public AceFate? SettleAce(int aceId, bool downed, bool bailed, int threat)
    {
        if (Rivals.Ace(aceId) is not { State: AceState.Active } ace)
        {
            return null;
        }

        if (downed && !ace.Law && Rivals.Of(ace.Gang) is { } rival)
        {
            rival.Grudge += Tunes.Heat.RivalGrudgePerAce;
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

    /// <summary>Applies a flown sortie to the career and closes the active contract. A met primary pays
    /// the fee with any weather's share, a bonus per secondary and each bonus objective
    /// met, or a tip's haul (<see cref="SortieResult.LootShare"/>). A <see cref="SortieResult.Ferried"/> one is charged the ferry fee per plane flown and skull. Each
    /// plane takes its damage and kills, a crashed one a wreck. Each flier is credited (<see cref="Hands.AwardExperience"/>), each crashed one
    /// rolls for injury and the pairing becomes <see cref="LastPairing"/>. The wrecks fill
    /// <see cref="Spoils.Salvage"/>, fired stock leaves the hold, <see cref="Spoils.TakePrizes"/> runs and the days pass.</summary>
    public SortieOutcome CompleteSortie(SortieResult result, Func<int, LoadoutDef?>? stockFit = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        var contract = Jobs.ActiveContract ?? throw new InvalidOperationException("no contract is active");
        if (contract.Job == JobType.AirRace)
        {
            return SettleRace(contract, result);
        }

        // C23: what the sortie moves, read back before the days pass for the debrief.
        var (standingBefore, heatBefore, fameBefore) = (Standing.All.ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal), Notoriety.Heat, Notoriety.Fame);
        // The weather's or rolled night's share and the rolled kind's are added as the board showed them (ContractModifiers.Fee).
        var modifiers = ContractModifiers.Roll(contract, CareerWeather.Shipped, Tunes);
        double share = (result.WeatherFlown || result.NightFlown ? Tunes.Contracts.WeatherFeeShare : 0.0) + (result.OverlayFlown ? modifiers.OverlayShare(Tunes) : 0.0);
        int weather = (int)Math.Round(contract.Fee * share, MidpointRounding.AwayFromZero);
        int fee = result.PrimaryMet ? contract.Terms.FeeOf(contract.Fee, Tunes) + weather : 0;
        if (contract.Tip)
        {
            fee = contract.Treasure == null ? (int)Math.Round(contract.Haul * (result.PrimaryMet ? 1.0 : result.LootShare), MidpointRounding.AwayFromZero) : 0;
        }

        string? patron = Marque.Patron;
        bool served = Service.Patron != null;
        (int, int)? service = Service.Count(contract, result.PrimaryMet) ? (Service.Flown, Tunes.Heat.ServiceSorties) : null;

        if (contract.Job == JobType.Smuggling)
        {
            fee = (int)Math.Round(fee * Tunes.Contracts.SmugglePay(result.Alerts), MidpointRounding.AwayFromZero);
        }

        // An exhibition pays its share of the zones flown, a met primary or not.
        if (contract.Job == JobType.Exhibition)
        {
            fee = (int)Math.Round((contract.Terms.FeeOf(contract.Fee, Tunes) + weather) * CareerTunes.ExhibitionPay(result),
                MidpointRounding.AwayFromZero);
        }

        // The prize court keeps its share of a haul, and the patron pays its bounties whatever the contract's outcome.
        double courtShare = Marque.CourtShare(contract);
        int court = contract.Tip ? (int)Math.Round(fee * courtShare, MidpointRounding.AwayFromZero) : 0;
        fee -= court;
        int bounties = Marque.Earned(contract, result);
        if (bounties > 0)
        {
            Ledger.Earn(Day, LedgerCategory.Bounty, bounties, FormattableString.Invariant($"{Factions.NameOf(patron!)}, contract {contract.Id}"));
        }

        // The bonus shares the base fee or the haul, so a Fee point pays once, not again per secondary.
        int bonus = result.PrimaryMet
            ? (int)Math.Round((contract.Fee + contract.Haul) * Tunes.SecondaryBonusShare * Math.Max(0, result.SecondariesMet), MidpointRounding.AwayFromZero)
            : 0;

        // B18: every bonus the contract rolled, met or not; the first Reveals of them the board showed.
        int shown = modifiers.BonusesShown(Jobs.Reveals(modifiers.Hidden)).Count;
        var bonuses = modifiers.Bonuses
            .Select((b, i) => new BonusOutcome(b, result.PrimaryMet && result.BonusesMet.Contains(b.Kind), i < shown))
            .ToList();
        int bonusPay = bonuses.Where(b => b.Met).Sum(b => b.Objective.Pay);
        if (fee + bonus + bonusPay > 0)
        {
            Ledger.Earn(Day, contract.Tip ? LedgerCategory.Sale : LedgerCategory.ContractFee, fee + bonus + bonusPay,
                FormattableString.Invariant($"{(contract.Tip ? "haul of " : string.Empty)}contract {contract.Id}"));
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
        // B14: a loan goes home at its lender's cost.
        int owned = result.Planes.Count(r => r.Plane >= 0);
        int ferry = result.Ferried && !defence ? owned * contract.Threat * Tunes.FerryFeePerThreat : 0;
        Ledger.Charge(Day, LedgerCategory.Ferry, ferry, FormattableString.Invariant($"{owned} plane(s) home from contract {contract.Id}"));

        var wrecked = new List<int>();
        int repairsBefore = RepairQuoteOf(result);
        var (rounds, rockets) = ApplyReports(result, wrecked);

        // B16: the rebels' planes held by reference, since a plane leaving the gang moves every later index. A downed one is a wreck.
        var rebels = result.Rebels.Where(r => r.Plane >= 0 && r.Plane < _planes.Count)
            .Select(r => (Report: r, Plane: _planes[r.Plane], Member: Hands.Member(r.Pilot))).ToList();
        foreach (var (report, plane, _) in rebels.Where(r => r.Report.Downed))
        {
            plane.Wreck();
            wrecked.Add(report.Plane);
        }

        CreditExpenses(contract, result, repairsBefore);
        var injuries = CreditFliers(result);
        Spoils.RollSalvage(result, Tunes.SalvagePoints(contract.Threat, contract.Terms.Salvage));
        var prizes = Spoils.TakePrizes(result, contract.Threat, stockFit, courtShare, contract.TargetFaction);
        var treasure = result.PrimaryMet ? contract.Treasure : null;
        Spoils.StowTreasure(treasure);
        var captives = Spoils.TakeCaptives(result, contract);
        // A lost rescue leaves its wingman to the day's sweep (Jobs.LoseUnrescued).
        var (downedWingmen, lostWingmen) = Jobs.SettleRescues(contract, result);
        (Jobs.ActiveContract, Jobs.Launch) = (null, null);
        // The law's hunt beaten, every raider down, cools the heat below the hunt's line for a while.
        bool huntBeaten = defence && Jobs.PendingDefenceKind == DefenceKind.Hunt && result.PrimaryMet;
        var (plunder, cells) = defence ? Jobs.EndDefence(lost: !result.PrimaryMet, result.GasbagsLost, result.HullLost) : (0, false);
        if (huntBeaten)
        {
            Notoriety.Add(-Tunes.HeatHuntBeaten);
        }

        Hands.WeighSortie(contract, result.PrimaryMet, fee + bonus + bonusPay + bounties, injuries);
        Standing.Weigh(contract, result.PrimaryMet, Factions.Shipped, Tunes);
        int? warned = Jobs.WeighWarning(contract, result.PrimaryMet);

        // B13: a double-cross turns at the met primary, so its employer loses the contract's gain and more.
        if (modifiers.DoubleCross && result.PrimaryMet)
        {
            Standing.Change(contract.EmployerFaction, -(Tunes.Heat.StandingGain + Tunes.DoubleCrossStandingLoss));
        }

        // B16: a fight within the gang is nobody's business, so it draws neither heat nor fame.
        if (contract.Event is not (EventSortieKind.PilotDuel or EventSortieKind.Mutiny))
        {
            Notoriety.Weigh(contract, result);
        }

        // After the heat, which the letter held at the launch still spares.
        Marque.Weigh(contract);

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
        var deserters = Jobs.SettleRebels(contract, rebels);
        if (contract.Event is { } flown && flown != EventSortieKind.CameraPlane)
        {
            Jobs.ClearEventSortie();
        }
        var standing = standingBefore.Keys.Union(Standing.All.Keys, StringComparer.Ordinal)
            .Select(f => (f, Delta: Standing.Of(f) - standingBefore.GetValueOrDefault(f))).Where(s => s.Delta != 0)
            .ToDictionary(s => s.f, s => s.Delta, StringComparer.Ordinal);
        (int heat, int fame) = (Notoriety.Heat - heatBefore, Notoriety.Fame - fameBefore);

        // Posted as of the day the sortie ends, before the days can open another chain of the broker's.
        var next = result.PrimaryMet ? Broker.Continue(contract, Day + Tunes.Contracts.SortieDays) : null;

        // After the damage: the days work only planes left in the queue, never this sortie's fliers.
        // They pass under an event a payday raised while the contract waited.
        AdvanceDays(Tunes.Contracts.SortieDays, inPort: true);
        return new SortieOutcome(fee, bonus, rounds, rockets, wrecked, injuries, ferry, prizes, plunder, cells)
        { Court = court, Bounties = bounties, LetterEnded = Marque.Patron == null ? patron : null, Served = served, ServiceFlown = service, Treasure = treasure, WarnedUntil = warned, Next = next, Captives = captives, Bonuses = bonuses, Aces = aces, Traitor = traitor, Deserters = deserters, StudioPay = studio, Standing = standing, Heat = heat, Fame = fame, Downed = downedWingmen, Lost = lostWingmen };
    }

    /// <summary>Applies the running Legends act's mission result. A met mission is paid first (<see cref="Legends.Pay"/>), its
    /// plane gated on <paramref name="objectives"/>, the completed-objective mask <see cref="Campaign.CampaignProgression"/>
    /// reads. A <paramref name="flown"/> result lands its planes as a contract's do (B11). The sortie's days pass under the
    /// act. A met mission moves it on, a failed one leaves it waiting (<see cref="Legends.Record"/>). Null, changing
    /// nothing, with no act running or the career finished.</summary>
    public LegendsResult? CompleteLegendsMission(bool met, int objectives = 0, SortieResult? flown = null)
    {
        // The result landed, so an Ironman's saved launch is spent whatever follows.
        Jobs.DropLaunch();
        if (Finished || Legends.Running is not { } act)
        {
            return null;
        }

        var result = (met ? Legends.Pay(act, objectives) : new LegendsResult(act)) with { Seq = act.NextMission ?? 0 };
        if (flown != null)
        {
            var wrecked = new List<int>();
            var (rounds, rockets) = ApplyReports(flown, wrecked);
            var injuries = CreditFliers(flown);
            // No WeighSortie runs here, so a comrade killed costs the crew as a contract's death does.
            Hands.ShakeCrew(-Tunes.Crew.MoraleDeath * injuries.Count(i => i.Outcome == InjuryOutcome.Killed && i.Member.Role != CrewRole.Captain), MoraleCause.Killed);
            result = result with { Flown = new SortieOutcome(0, 0, rounds, rockets, wrecked, injuries) };
        }

        AdvanceDays(Tunes.Contracts.SortieDays, inPort: true);
        Legends.Record(met);
        return result;
    }

    /// <summary>Restores a saved career exactly, its tunes derived from its <paramref name="options"/>; the store's seam.</summary>
    internal static CareerState Restore(string name, ulong seed, int day, Ledger ledger, IEnumerable<PlaneInstance> planes, Contract? active, CareerOptions options)
    {
        var state = new CareerState(name, seed, ledger) { Day = day, Options = options, Tunes = CareerTunes.Default.For(options) };
        state.Jobs.ActiveContract = active;
        state._planes.AddRange(planes);
        state.Legends.Lay();
        foreach (var port in state.Voyage.Ports)
        {
            port.Recruits.Restock(port.Seed, state.Week, state.Tunes);
        }

        return state;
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

    // An air race takes its stake and pays its purse by the captain's place. A sporting event, it moves no plane, flier, standing or heat.
    private SortieOutcome SettleRace(Contract contract, SortieResult result)
    {
        string note = FormattableString.Invariant($"air race {contract.Id}");
        int purse = Tunes.Contracts.AirRacePurse(contract.Stake, result.RacePlace);
        Ledger.Charge(Day, LedgerCategory.Wager, contract.Stake, note);
        if (purse > 0)
        {
            Ledger.Earn(Day, LedgerCategory.Wager, purse, note);
        }

        (Jobs.ActiveContract, Jobs.Launch) = (null, null);
        AdvanceDays(Tunes.Contracts.SortieDays, inPort: true);
        return new SortieOutcome(purse, 0, 0, 0, Array.Empty<int>(), Array.Empty<CrewInjury>()) { Stake = contract.Stake };
    }

    // A new career's mooring, heat and standing from its options, before its first boards roll at that standing.
    // Only the mooring moves: every port keeps the seed it draws on, so Kapuai's board is a Kapuai start's.
    private void StartAt()
    {
        var port = CareerPorts.StartOf(Options.Region);
        Voyage.MoorAt(port.Id);
        if (Options.Position == StartingPosition.Privateer)
        {
            Standing.Change(port.Nation, Tunes.PrivateerStart.Standing);
            Marque.Patron = port.Nation;
        }
        else if (Options.Position == StartingPosition.Notorious)
        {
            Notoriety.Heat = Tunes.NotoriousStart.Heat;
            Notoriety.HeatRegion = port.Region;
            foreach (string nation in CareerPorts.All.Select(p => p.Nation).Distinct())
            {
                Standing.Change(nation, Tunes.NotoriousStart.Standing);
            }
        }
    }

    // Away from port the shipyard holds its work and the queue runs at the trip's rate. A finished career's calendar stops.
    // A Legends act opens before the day's payday, so an event that payday rolls is held by the act it starts.
    private void AdvanceDays(int days, bool inPort)
    {
        for (int i = 0; i < days && !Finished; i++)
        {
            Day++;
            if (inPort)
            {
                Legends.Open();
            }

            foreach (var port in Voyage.Ports)
            {
                port.Board.Refresh(port.Seed, Day, Tunes, Standing, Notoriety.Fame, Rivals.HeldAt(port.Port.Id, Day), Rivals, Jobs.FlownPresets, Jobs.FlownScenarios);
            }

            Jobs.LoseUnrescued();

            Hands.Heal();
            Broker.Deliver();
            if (inPort)
            {
                Zeppelin.WorkShipyard();
            }

            Workshop.Work(Workshop.WorkHoursPerDay(inPort));
            Hands.DaysAway += inPort ? 0 : 1;
            if (Day % CareerTunes.DaysPerWeek == 0)
            {
                Payday(inPort);
                // The hunt comes on the week's heat, before the payday cools it.
                if (Notoriety.HuntOn)
                {
                    Jobs.RaiseDefence(DefenceKind.Hunt);
                }

                Notoriety.PayTheLaw(inPort);

                if (inPort)
                {
                    Jobs.RollEvent(EventTrigger.Payday);
                }
            }

            if (inPort)
            {
                Broker.PostJobs();
                Service.PostOrder();
            }
        }
    }

    private void Payday(bool inPort)
    {
        Service.Pay();
        bool wagesMet = Ledger.CanAfford(Hands.WageBill);
        Ledger.Charge(Day, LedgerCategory.Wages, Hands.WageBill);
        Ledger.Charge(Day, LedgerCategory.Upkeep, Zeppelin.WeeklyUpkeep);
        Ledger.Charge(Day, LedgerCategory.Upkeep, PlaneUpkeep, FormattableString.Invariant($"{_planes.Count} planes"));
        Jobs.WeighDebt(Ledger.ServiceDebt(Day, Tunes));
        Hands.WeighWeek(wagesMet);
        Hands.Feed(inPort);
        foreach (var port in Voyage.Ports)
        {
            port.Shelf.Restock(port.Seed, Week, Tunes, Tunes.StandingStockFactors[Standing.TierOf(port.Port.Nation, Tunes)], port.Port.Cheap);
            port.Recruits.Restock(port.Seed, Week, Tunes, HeatRules.RecruitLift(Notoriety.Fame, Tunes));
        }

        People.CastRecruits();
        Broker.NewWeek();
        Service.CloseTerm();
        Rivals.Tick(Week, Day, Voyage.Ports, Tunes);
    }

    // Each report onto its plane: its sortie, kills, parts hit and armour lost, a crash's wreck, and its stock fired out of the hold.
    private (int Rounds, int Rockets) ApplyReports(SortieResult result, List<int> wrecked)
    {
        int rounds = 0;
        int rockets = 0;
        foreach (var report in result.Planes)
        {
            // B14: a loan's wear and loss are its lender's; the stock it fired was the hold's.
            if (report.Plane >= 0)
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

        return (rounds, rockets);
    }

    // Each flier's sortie credited, each crashed flier's injury rolled, and the pairing kept for the next flight check.
    private List<CrewInjury> CreditFliers(SortieResult result)
    {
        // The award comes before anything that may take a pilot off the crew, so their last sortie counts.
        var pilotByPlane = result.Planes.Where(r => r.Pilot != null).ToDictionary(r => r.Plane, r => r.Pilot!.Value);
        Hands.AwardExperience(result, pilotByPlane);
        // A relaunched captain crashed twice keeps the worse of the rolls made at the downs. A co-op guest's pilot was not aboard.
        var injuries = result.Planes.Where(r => r.Crashed && r.Guest == null && (r.Pilot == null || r.Pilot != result.Turned))
            .GroupBy(r => r.Pilot)
            .SelectMany(g => g.Key == null ? g : g.OrderByDescending(r => r.Injury ?? InjuryOutcome.Unhurt).Take(1))
            .Select(Hands.RollInjury).OfType<CrewInjury>().ToList();
        var pairing = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (plane, pilot) in pilotByPlane.Where(p => p.Key >= 0))
        {
            pairing[_planes[plane].Build.Name] = pilot;
        }

        LastPairing = pairing;
        return injuries;
    }

    // The work queue's quote for every plane the sortie flew, at the current pairing.
    private int RepairQuoteOf(SortieResult result) => result.Planes.Where(r => r.Plane >= 0).Sum(r => Workshop.ShopQuote(r.Plane).Cost);

    // The employer's negotiated share of the stock fired at catalogue price and of the repair quote
    // the sortie added. Slug has no price. It is credited whether or not the primary was met.
    // The whole cost is kept for the next offers' estimate.
    private void CreditExpenses(Contract contract, SortieResult result, int repairsBefore)
    {
        double stock = result.Planes.Sum(r =>
            r.RoundsFired.Sum(p => PortShelf.RoundsValue(p.Key, p.Value, Tunes))
            + r.RocketsFired.Sum(p => (double)p.Value * Tunes.Market.RocketPrice(p.Key)));
        int repairs = Math.Max(0, RepairQuoteOf(result) - repairsBefore);
        Jobs.SortieCosts = Jobs.SortieCosts.Append((int)Math.Round(stock + repairs, MidpointRounding.AwayFromZero)).TakeLast(Tunes.ExpensesEstimateSorties).ToArray();
        int credit = (int)Math.Round((stock + repairs) * contract.Terms.ExpensesShare(Tunes), MidpointRounding.AwayFromZero);
        if (credit > 0)
        {
            Ledger.Earn(Day, LedgerCategory.Expenses, credit, FormattableString.Invariant($"contract {contract.Id}"));
        }
    }

}
