using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Generated;

namespace CSVM.Session.Career;

/// <summary>The job a contract asks for. Phase 1 has two; the design lists the rest.</summary>
public enum JobType
{
    Patrol,
    Strike,

    /// <summary>A base defence against raiders who ambushed a trip (zeppelin-travel decision 16); never
    /// on a board (<see cref="CareerSorties.CanFly"/>), taken through <see cref="Jobs.TakeDefence"/>.</summary>
    Defence,

    /// <summary>Find and shoot down the contract's <see cref="RolledAce"/>, who flies with an escort (phase 4).</summary>
    Bounty,

    /// <summary>The captain alone against the contract's ace, guns only (phase 4).</summary>
    Duel,

    /// <summary>Defend a client's zeppelin, <see cref="SiteCatalogue.Client"/>, against two raider waves
    /// (phase 4 B16). The contract is lost with its hull.</summary>
    ClientDefence,

    /// <summary>Bring down an enemy zeppelin, <see cref="SiteCatalogue.Assault"/>, flying its record's
    /// route with an escort (phase 4 B12). Its cannons are a secondary, the hull or its engines the primary.</summary>
    ZeppelinAssault,

    /// <summary>Raid a cargo zeppelin, <see cref="SiteCatalogue.Cargo"/>, flying its route with an escort
    /// (phase 4 B11). It strikes like a prize; boarding it takes its crates. Destroying it takes nothing.</summary>
    CargoRaid,

    /// <summary>Keep a client's zeppelin, <see cref="SiteCatalogue.Client"/>, alive on its record's route
    /// against two raider waves for <see cref="CareerTunes.EscortSeconds"/> (phase 4 B14). The contract is lost with its hull.</summary>
    Escort,

    /// <summary>Defend a client's ground site, placed as a strike's cluster on the player's team, against
    /// two raider waves (phase 4 B19). Lost when more than <see cref="SortieTunes.GroundDefenceLossShare"/> of
    /// its buildings fall, won when both waves are down.</summary>
    GroundDefence,

    /// <summary>Pass every <see cref="MissionSpec.Waypoints"/> checkpoint under its ceiling, then leave. The board converts
    /// <see cref="ContractTunes.ReconChance"/> of its offers on <see cref="ContractBoard.ReconStream"/>, so no other offer moves.</summary>
    Recon,

    /// <summary>Fly every <see cref="MissionSpec.Waypoints"/> checkpoint to the last, the drop, under a ceiling over the whole route and
    /// inside <see cref="MissionGenerator.SmuggleClock"/> (B12). Each alert over the ceiling cuts the pay and calls the patrol. A broker's
    /// offer converts at <see cref="ContractTunes.SmuggleChance"/> on <see cref="ContractBoard.SmuggleStream"/>, so no other offer moves.</summary>
    Smuggling,

    /// <summary>The captain races a shipped course against AI rivals for a stake (<see cref="CareerSorties.RaceSpec"/>), paid by
    /// finishing place (<see cref="ContractTunes.AirRacePurse"/>). The board converts <see cref="ContractTunes.AirRaceChance"/> of its offers
    /// on <see cref="ContractBoard.AirRaceStream"/> where the world has a course, so no other offer moves.</summary>
    AirRace,

    /// <summary>A unique contract's stunt show (<see cref="UniqueContracts"/>): fly the world's danger zones in order while the studio's
    /// camera autogyros film it. The fee and the fame are paid by the share of zones flown. Never drawn by the board.</summary>
    Exhibition,

    /// <summary>Reach a downed pilot's site and hold it against two raider waves while a pickup plane lands, waits and leaves. Won
    /// as the pickup leaves the area, lost with it or the captain. The board converts <see cref="ContractTunes.RescueChance"/> of its
    /// offers on <see cref="ContractBoard.RescueStream"/>; a wingman who bailed out is offered on the moored board (<see cref="Contract.Downed"/>).</summary>
    Rescue,

    /// <summary>Keep a client's train (<see cref="MissionSpec.Train"/>) running its route against two raider waves. Won as it arrives, lost
    /// with its locomotive or the captain. A port whose biome has a train world (<see cref="TrainWorlds"/>) converts
    /// <see cref="ContractTunes.TrainDefenceChance"/> of its offers on <see cref="ContractBoard.TrainDefenceStream"/>, each flying one of them.</summary>
    TrainDefence,

    /// <summary>Stop an enemy train (<see cref="MissionSpec.Train"/>) before the end of its run. It flies an assault's escort ring and
    /// reserve, and its gun cars fire on the captain. Won as its locomotive dies, lost as it arrives or with the captain. Converted
    /// as <see cref="TrainDefence"/> is, at <see cref="ContractTunes.TrainAttackChance"/> on <see cref="ContractBoard.TrainAttackStream"/>.</summary>
    TrainAttack,
}

/// <summary>The kind of employer that offers a contract; <see cref="Factions.KindsOf"/> names the
/// faction kinds behind each. ⚠ The board draws the first four, so a value before <see cref="Broker"/> re-rolls every pinned seed's offer.</summary>
public enum EmployerKind
{
    Nation,
    Corporation,
    Militia,
    Broker,

    /// <summary>A pirate gang (#478), never drawn: the board converts <see cref="ContractTunes.PirateEmployerChance"/> of the offers
    /// of a gang's job on <see cref="ContractBoard.PirateStream"/>. Its work draws a broker's heat and double-cross chance.</summary>
    Pirate,
}

/// <summary>The negotiation points a contract was accepted on, spent on its fee, its salvage points,
/// its expenses and No questions, less heat (<see cref="Jobs.Accept(int, Negotiation)"/>). The
/// default spends none, as the board's offers and an older save's contract do. What a point buys is the tunes'.</summary>
public readonly record struct Negotiation(int Fee, int Salvage, int Expenses, int NoQuestions = 0)
{
    public static Negotiation None => default;

    public int Points => Fee + Salvage + Expenses + NoQuestions;

    /// <summary>The share of the contract's heat the gang still draws, <see cref="ContractTunes.NoQuestionsHeatCut"/>
    /// less per No questions point and never below none.</summary>
    public double HeatShare(CareerTunes tunes) => Math.Max(0, 1 - (NoQuestions * tunes.Contracts.NoQuestionsHeatCut));

    /// <summary>The fee a met primary pays: <paramref name="baseFee"/> plus
    /// <see cref="ContractTunes.NegotiatedFeeShare"/> of it per Fee point.</summary>
    public int FeeOf(int baseFee, CareerTunes tunes) =>
        baseFee + (int)Math.Round(baseFee * Fee * tunes.Contracts.NegotiatedFeeShare, MidpointRounding.AwayFromZero);

    /// <summary>The share of a sortie's costs the employer pays, <see cref="ContractTunes.NegotiatedExpensesShare"/>
    /// per point and never more than all of them.</summary>
    public double ExpensesShare(CareerTunes tunes) => Math.Min(1.0, Expenses * tunes.Contracts.NegotiatedExpensesShare);
}

/// <summary>One offer on the board, whose sortie the mission generator builds from <see cref="Seed"/>, so it always flies the same
/// mission. It expires on <see cref="ExpiresOn"/> and flies its port's world, <see cref="Chapter"/>, or over it the
/// <see cref="Generated"/> world. An accepted one carries its <see cref="Terms"/>, and a taken air race its <see cref="Stake"/>;
/// a base defence's faction ids are null. A trusted employer's offer may carry a
/// friendly flight, <see cref="Support"/>, and any offer a hidden betrayal, <see cref="DoubleCross"/> (<see cref="ContractModifiers.Crosses"/>).
/// A <see cref="Tip"/> pays no fee: a faction names a target, and the gang keeps its <see cref="Haul"/> or its <see cref="Treasure"/>.
/// Event sorties and defences on the way name their kind in <see cref="Event"/> or <see cref="OnTheWay"/>, a wingman's rescue his crew id in <see cref="Downed"/>.</summary>
public sealed record Contract(
    int Id,
    JobType Job,
    EmployerKind Employer,
    int Threat,
    int Fee,
    int OfferedOn,
    int ExpiresOn,
    ulong Seed,
    string Chapter = CareerPorts.StartWorld,
    Negotiation Terms = default,
    string? EmployerFaction = null,
    string? TargetFaction = null,
    bool Support = false,
    bool DoubleCross = false,
    EventSortieKind? Event = null,
    GeneratedStage? Generated = null,
    DefenceKind? OnTheWay = null,
    int Stake = 0,
    int? Preset = null, // A unique contract's Instant Action preset (UniqueContracts).
    int? Downed = null,
    string? Scenario = null, // A unique contract's scenario id and the file's hash when offered (UniqueContracts.ScenarioOf).
    string? ScenarioHash = null,
    int Haul = 0, // A tip's haul in dollars, above 0 on every tip.
    Treasure? Treasure = null, // What a tip brings home instead of its haul's cash.
    bool Warned = false, // Whether a failed tip warned the target, set as the tip is taken (Jobs.AsFlown).
    string? Broker = null, // The broker who sold the tip, passed on the commission or runs the chain. A nation's chain and a patron's order name the employer.
    int ChainStep = 0, // A chain's step, from 1 to its last, and how many it has; 0 outside a chain.
    int ChainSteps = 0)
{
    /// <summary>Whether this is a tip on a target, flown for its haul and for nobody's fee.</summary>
    public bool Tip => Haul > 0;

    /// <summary>The faction the offer names behind it: the employer, or the broker or patron who passed on a tip. Null for any other tip,
    /// whose <see cref="EmployerFaction"/> stays unnamed: an enemy of the target that may hear of it (<see cref="Standing.Weigh"/>).</summary>
    public string? Sponsor => Tip ? Broker : EmployerFaction;

    /// <summary>What a tip's haul is worth, its treasure or its cash; 0 on a commission.</summary>
    public int HaulValue => Treasure?.Value ?? Haul;

    /// <summary>Whether this is a chain's last step, the marked target its jobs led to.</summary>
    public bool Marked => ChainSteps > 0 && ChainStep == ChainSteps;

    /// <summary>Whether this is a militia patron's order (<see cref="ContractBoard.ServiceOrder"/>), which names the patron as its own broker.</summary>
    public bool Order => Broker != null && Broker == EmployerFaction && ChainSteps == 0 && !Tip && Employer != EmployerKind.Broker;

    /// <summary>Whether this is a unique contract, of a preset or a scenario, flown as set up.</summary>
    public bool Unique => Preset != null || Scenario != null;
}

/// <summary>
/// One port's contract board. Each day expired offers drop and empty slots refill to the board
/// size, rolled from the port's seed and the day. Every offer flies the port's world, a job that
/// world can fly (<see cref="CareerSorties.CanFly"/>), and a generated world's port offers only that world. The region's
/// threat floor is the lowest rating offered, and lower ratings come more often than high ones. A board in a region with a
/// generated world's port also offers that port's contracts after its own (PLAN-generated-worlds decision 27), on ids below 0.
/// </summary>
public sealed class ContractBoard
{
    /// <summary>The most neighbour offers a board holds at once, so the board page's rows fit its paper.</summary>
    public const int MaxNeighbourOffers = 2;

    /// <summary>The dice stream deciding whether an own offer brings a neighbour offer, keyed by the own offer's id.</summary>
    public const string NeighbourStream = "board generated";

    /// <summary>The dice stream deciding whether an offer is a recon, keyed by the offer's id. ⚠ Never <c>"board"</c>: a job
    /// drawn there moves every later job's draw. Its name keeps every pinned suite seed's first offer unconverted.</summary>
    public const string ReconStream = "board-recon";

    /// <summary>The dice stream deciding whether a broker's offer is a smuggling run, keyed as <see cref="ReconStream"/>. Its name
    /// keeps every pinned suite seed's first offer unconverted.</summary>
    public const string SmuggleStream = "board-smuggling-run";

    /// <summary>The dice stream deciding whether an offer of a gang's job goes to a pirate gang, keyed as <see cref="ReconStream"/>.
    /// Its number keeps every pinned suite seed's first offer unconverted at a chance up to 0.4.</summary>
    public const string PirateStream = "board-pirates-149646";

    /// <summary>The dice stream deciding whether an offer is an air race, keyed as <see cref="ReconStream"/>. Its number keeps every
    /// pinned suite or unit test seed's first offer unconverted at a chance up to 0.18.</summary>
    public const string AirRaceStream = "board-air-race-142337";

    /// <summary>The dice stream deciding whether an offer is a rescue, keyed as <see cref="ReconStream"/>. Its number keeps every
    /// pinned suite seed's first offer unconverted.</summary>
    public const string RescueStream = "board-rescue-2";

    /// <summary>The dice stream deciding whether an offer is a train defence, keyed as <see cref="ReconStream"/>. Only a port with a train
    /// world converts one, which the start port, every pinned suite seed's board, never is.</summary>
    public const string TrainDefenceStream = "board-train-defence";

    /// <summary>The dice stream deciding whether an offer is a train attack, keyed and gated as <see cref="TrainDefenceStream"/>.</summary>
    public const string TrainAttackStream = "board-train-attack";

    /// <summary>The dice stream drawing a train job's world from its biome's <see cref="TrainWorlds.WorldsOf"/>, keyed by the contract's seed.</summary>
    public const string TrainWorldStream = "train world";

    /// <summary>The dice stream deciding whether an offer is about a set piece, which and in which world of
    /// <see cref="SetPieceWorlds.WorldsOf"/>, keyed by the contract's seed. Its job, terms and every other offer stay as rolled.</summary>
    public const string SetPieceStream = "set piece world";

    /// <summary>The dice stream deciding whether an offer is a commission or a tip, keyed as <see cref="ReconStream"/>. Draw 1 picks
    /// the job of a tip whose rolled job has nothing to take, draw 2 whether its haul is a treasure.</summary>
    public const string TipStream = "board-tip";

    /// <summary>The id a wingman's rescue offer takes less his crew id: below every neighbour offer's, so it takes no slot or draw.</summary>
    public const int DownedIdBase = -1_000_000;

    /// <summary>The id a broker's tip takes less its week and index: below every rescue's, so it takes no slot or draw.</summary>
    public const int BrokerIdBase = -1_000_000_000;

    /// <summary>The id a militia service's order takes less its week: between the rescues' and the brokers'.</summary>
    public const int ServiceIdBase = -900_000_000;

    /// <summary>The dice stream a service order rolls on, keyed by its id.</summary>
    public const string ServiceStream = "board-service";

    /// <summary>The dice stream a broker's tip rolls on, keyed by its id.</summary>
    public const string BrokerTipStream = "board-broker-tip";

    /// <summary>The dice stream a broker chain's job rolls on, keyed by its id.</summary>
    public const string BrokerJobStream = "board-broker-job";

    /// <summary>The jobs a broker hires for on the way to a marked target: look, carry, fetch, clear the sky, kill an ace.
    /// Every world flies the last two.</summary>
    public static readonly IReadOnlyList<JobType> BrokerJobs = new[] { JobType.Recon, JobType.Smuggling, JobType.Rescue, JobType.Patrol, JobType.Bounty };

    /// <summary>The jobs a patron orders its militia on: guard, patrol, look, hunt an ace. Every world flies a patrol.</summary>
    public static readonly IReadOnlyList<JobType> ServiceJobs = new[] { JobType.Patrol, JobType.Escort, JobType.ClientDefence, JobType.GroundDefence, JobType.Recon, JobType.Bounty };

    /// <summary>The jobs a gang can fly for the loot alone, the only ones a tip names.</summary>
    public static readonly IReadOnlyList<JobType> LootJobs = new[] { JobType.CargoRaid, JobType.ZeppelinAssault, JobType.Strike, JobType.Smuggling, JobType.TrainAttack };

    // The neighbour offer's own draws, keyed as NeighbourStream.
    private const string NeighbourOfferStream = "board generated offer";

    private readonly List<Contract> _offers = new();
    private readonly Port _port;

    /// <summary>The board of <paramref name="port"/>, the start port's when null.</summary>
    public ContractBoard(Port? port = null)
    {
        _port = port ?? CareerPorts.Start;
    }

    public IReadOnlyList<Contract> Offers => _offers;

    /// <summary>The next id a new offer takes. Saved, so ids never repeat on one port's board.</summary>
    public int NextId { get; private set; } = 1;

    /// <summary>The first offer of a fresh board seeded with <paramref name="seed"/> on day 1, the
    /// contract <c>--career-seed=</c> flies with no career behind it. Its danger is its region's. An air race there keeps the job it converted, since a race
    /// is no generated sortie, and no tip changes its job.</summary>
    public static Contract FirstOffer(ulong seed)
    {
        var board = new ContractBoard();
        board.Refresh(seed, 1, CareerTunes.Default.Paid() with { Contracts = CareerTunes.Default.Paid().Contracts with { AirRaceChance = 0 } });
        return board.Offers[0];
    }

    /// <summary>The generated world an offer of <paramref name="job"/> seeded <paramref name="seed"/> flies at <paramref name="port"/>, null at an
    /// original world's port. A train job flies one of its biome's <see cref="TrainWorlds.WorldsOf"/>, drawn on <see cref="TrainWorldStream"/>.
    /// A rolled world's rail may give no route. At <see cref="ContractTunes.SetPieceChance"/> a job that can be about a set piece flies a world
    /// that holds one and names it, on a coast where <see cref="Port.StageFor"/> rolled one. Any other flies that rolled world.</summary>
    public static GeneratedStage? WorldOf(Port port, JobType job, ulong seed, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(port);
        if (job is JobType.TrainDefence or JobType.TrainAttack && port.Biome != null && TrainWorlds.WorldsOf(port.Biome) is { Count: > 0 } worlds)
        {
            return worlds[CareerDice.For(seed, TrainWorldStream).Range(0, 0, worlds.Count - 1)];
        }

        var rolled = port.StageFor(seed, tunes);
        var dice = CareerDice.For(seed, SetPieceStream);
        if (rolled != null && dice.Unit(0) < tunes.Contracts.SetPieceChance
            && SetPieceWorlds.KindsOf(job).Select(k => SetPieceWorlds.WorldsOf(k, rolled.Biome).Where(w => w.Coast == rolled.Coast).ToList()).Where(w => w.Count > 0).ToList() is { Count: > 0 } kinds)
        {
            var holding = kinds[dice.Range(1, 0, kinds.Count - 1)];
            return holding[dice.Range(2, 0, holding.Count - 1)];
        }

        return rolled;
    }

    /// <summary>Drops offers expired before <paramref name="day"/> and refills empty slots, each on its
    /// employer's terms by <paramref name="standing"/>. The gang's <paramref name="fame"/> lifts some new
    /// offers' threat (<see cref="Heat.ReachesHigh"/>). <paramref name="held"/> slots stay empty: the
    /// unexpired offers rivals took, so no later offer moves. A neighbour offer takes no slot, id or draw of the board's own, and stands
    /// after them, so no own offer moves or changes place. The targets favour <paramref name="rivals"/> homed in the region.
    /// Last stands one unique (<see cref="UniqueContracts"/>), a preset not <paramref name="taken"/>, else on some days a scenario not in <paramref name="takenScenarios"/>.</summary>
    public void Refresh(ulong careerSeed, int day, CareerTunes tunes, Standing? standing = null, int fame = 0, int held = 0, Rivals? rivals = null,
        IReadOnlyCollection<int>? taken = null, IReadOnlyCollection<string>? takenScenarios = null)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        // A scenario offer whose file is gone or changed since is withdrawn, never flown under the old pay. A launch that read no
        // player folder cannot tell gone from unread, so it keeps a player scenario's offer.
        var library = ScenarioLibrary.Current;
        _offers.RemoveAll(c => c.ExpiresOn < day || (c.Scenario is { } id && UniqueContracts.ScenarioOf(c) == null
            && (library.PlayerFolder != null || library.Find(id) != null)));
        var neighbour = _port.Biome == null ? CareerPorts.All.FirstOrDefault(p => p.Region == _port.Region && p.Biome != null) : null;
        int own;
        while ((own = _offers.Count(c => c.Id > 0)) + held < tunes.Contracts.BoardSize)
        {
            int id = NextId++;
            _offers.Insert(own, Roll(CareerDice.For(careerSeed, "board", id), careerSeed, id, Heat.ReachesHigh(careerSeed, id, fame, tunes), _port, day, tunes, standing, rivals));
            if (neighbour != null && _offers.Count(c => c.Id < 0 && !c.Unique && c.Downed == null && c.Broker == null) < MaxNeighbourOffers
                && CareerDice.For(careerSeed, NeighbourStream, id).Unit(0) < tunes.Contracts.NeighbourGeneratedChance)
            {
                _offers.Add(Roll(CareerDice.For(careerSeed, NeighbourOfferStream, id), careerSeed, -id, Heat.ReachesHigh(careerSeed, -id, fame, tunes),
                    neighbour, day, tunes, standing, rivals));
            }
        }

        if (_offers.Any(c => c.Unique))
        {
            return;
        }

        if (UniqueContracts.OfferAt(_port, fame, taken, tunes) is { } preset)
        {
            _offers.Add(UniqueContracts.Offer(preset, _port, careerSeed, day, tunes));
        }
        else if (UniqueContracts.ScenarioAt(_port, fame, takenScenarios, careerSeed, day, tunes) is { } scenario)
        {
            _offers.Add(UniqueContracts.Offer(scenario, _port, careerSeed, day, tunes));
        }
    }

    /// <summary>Takes the offer <paramref name="id"/> off the board, or null when it is not there.</summary>
    public Contract? Accept(int id)
    {
        int index = _offers.FindIndex(c => c.Id == id);
        if (index < 0)
        {
            return null;
        }

        var contract = _offers[index];
        _offers.RemoveAt(index);
        return contract;
    }

    /// <summary>Puts a wingman's rescue, a bought tip or a broker's job, <paramref name="offer"/>, last on the board, where it takes no slot of the board's own.</summary>
    public void Post(Contract offer) => _offers.Add(offer);

    /// <summary>The tip a broker at <paramref name="port"/> sells under <paramref name="id"/>: a board's tip with
    /// <paramref name="factor"/> times the haul and the treasure chance. Pure in the port's seed and the id. Null where the port's world has nothing to take.</summary>
    internal static Contract? BrokerTip(Port port, ulong portSeed, int id, int day, double factor, CareerTunes tunes, Standing standing, Rivals rivals)
    {
        var richer = tunes with
        {
            Contracts = tunes.Contracts with { AirRaceChance = 0, CommissionShares = tunes.Contracts.CommissionShares.Select(_ => 0.0).ToArray(), HaulFactor = tunes.Contracts.HaulFactor * factor, TreasureChances = tunes.Contracts.TreasureChances.Select(c => c * factor).ToArray() },
        };
        return Roll(CareerDice.For(portSeed, BrokerTipStream, id), portSeed, id, reach: false, port, day, richer, standing, rivals) is { Tip: true } tip ? tip : null;
    }

    /// <summary>Step <paramref name="step"/> of <paramref name="steps"/> of <paramref name="broker"/>'s chain against <paramref name="target"/>, which the
    /// first step picks when null. A job pays a small fee and grows up to a skull more dangerous a step. Last comes the marked target, a
    /// tip worth <see cref="ContractTunes.BrokerChainHaul"/> a step. Nobody in a chain crosses the gang or sends support. A nation that runs one
    /// hires at its full fee, from 4 skulls, against one of its enemies or rival nations. Null only where the port's world has nothing to take.</summary>
    internal static Contract? BrokerStep(Port port, ulong portSeed, int id, int day, string broker, int step, int steps, string? target, CareerTunes tunes, Standing standing, Rivals rivals)
    {
        Contract? offer;
        var nation = Factions.Shipped.Of(broker) is { Kind: FactionKind.Nation } known ? known : null;
        var employer = nation != null ? EmployerKind.Nation : EmployerKind.Broker;
        if (step == steps)
        {
            offer = BrokerTip(port, portSeed, id, day, steps * tunes.Contracts.BrokerChainHaul, tunes, standing, rivals);
        }
        else
        {
            var jobs = BrokerJobs.Where(j => CareerSorties.CanFly(port.World, j)).ToArray();
            var dice = CareerDice.For(portSeed, BrokerJobStream, id);
            var job = jobs[dice.Range(0, 0, jobs.Length - 1)];
            int threat = nation != null ? Math.Min(5, step + 3) : dice.Range(1, 1, step + 1);
            var (min, max) = tunes.Contracts.FeeBand(threat);
            int fee = (int)Math.Round(dice.Range(2, min / 100, max / 100) * tunes.Contracts.FeeFactor(job) * (nation != null ? tunes.Contracts.StandingFeeFactors[Standing.Honoured] : tunes.Contracts.BrokerJobFee) * tunes.FeeScale, MidpointRounding.AwayFromZero) * 100;
            ulong seed = dice.Next(3);
            offer = Factions.Shipped.Assign(new Contract(id, job, employer, threat, fee, day, day + dice.Range(4, tunes.Contracts.MinExpiryDays, tunes.Contracts.MaxExpiryDays), seed,
                port.World, Generated: WorldOf(port, job, seed, tunes)), tunes, rivals);
        }
        if (nation != null && target == null)
        {
            var foes = nation.Enemies.Concat(nation.RivalNations ?? Array.Empty<string>()).Where(f => f != broker).ToList();
            target = foes.Count == 0 ? null : foes[CareerDice.For(portSeed, BrokerJobStream, id).Range(5, 0, foes.Count - 1)];
        }

        return offer == null ? null : offer with
        {
            Employer = nation != null ? employer : offer.Employer,
            EmployerFaction = broker,
            TargetFaction = target ?? offer.TargetFaction,
            Support = false,
            DoubleCross = false,
            Broker = broker,
            ChainStep = step,
            ChainSteps = steps,
        };
    }

    /// <summary>The job <paramref name="patron"/> orders its militia on from <paramref name="port"/>. Its danger and fee are a commission's at standing
    /// <paramref name="tier"/>. The target is one of its pirate enemies if it has any. Pure in the port's seed and the id.</summary>
    internal static Contract ServiceOrder(Port port, ulong portSeed, int id, int day, Faction patron, int tier, CareerTunes tunes)
    {
        var dice = CareerDice.For(portSeed, ServiceStream, id);
        var jobs = ServiceJobs.Where(j => CareerSorties.CanFly(port.World, j)).ToArray();
        var job = jobs[dice.Range(0, 0, jobs.Length - 1)];
        var band = tunes.Contracts.CommissionThreats?[tier] ?? (Min: 1, Max: 2);
        int threat = dice.Range(1, band.Min, band.Max);
        var (min, max) = tunes.Contracts.FeeBand(threat);
        int fee = (int)Math.Round(dice.Range(2, min / 100, max / 100) * tunes.Contracts.FeeFactor(job) * tunes.Contracts.StandingFeeFactors[tier] * tunes.FeeScale, MidpointRounding.AwayFromZero) * 100;
        ulong seed = dice.Next(3);
        var foes = patron.Enemies.Where(f => f != patron.Id).ToList();
        var gangs = foes.Where(f => Factions.Shipped.Of(f)?.Kind == FactionKind.PirateGang).ToList();
        foes = gangs.Count > 0 ? gangs : foes;
        var employer = patron.Kind switch
        {
            FactionKind.Nation => EmployerKind.Nation,
            FactionKind.Militia => EmployerKind.Militia,
            _ => EmployerKind.Corporation,
        };
        return new Contract(id, job, employer, threat, fee, day, day + dice.Range(4, tunes.Contracts.MinExpiryDays, tunes.Contracts.MaxExpiryDays), seed, port.World,
            EmployerFaction: patron.Id, TargetFaction: foes.Count == 0 ? null : foes[dice.Range(5, 0, foes.Count - 1)], Generated: WorldOf(port, job, seed, tunes), Broker: patron.Id);
    }

    /// <summary>Restores a saved board exactly.</summary>
    internal void Restore(int nextId, IEnumerable<Contract> offers)
    {
        NextId = nextId;
        _offers.Clear();
        _offers.AddRange(offers);
    }

    // Each flyable job as likely. B15's four are a modulo over draw 3, so B15's seeds keep their jobs.
    // Each later job then takes the slot on a draw of its own, 1 in its place in the list (reservoir
    // sampling). A seed changes job only when a later job takes it.
    private static JobType JobOf(JobType[] jobs, CareerDice dice)
    {
        int first = jobs.Count(j => j <= JobType.Duel);
        var job = jobs[dice.Range(3, 0, first - 1)];
        for (int i = first; i < jobs.Length; i++)
        {
            if (dice.Range(7 + i - first, 0, i) == 0)
            {
                job = jobs[i];
            }
        }

        return job;
    }

    // Port's offer id, on dice keyed by the id, so a second refill on one day never rolls a duplicate. Threat is
    // weighted toward the floor: the lower of two draws over [floor, 5], or when the gang's fame reaches, the
    // higher. The employer's standing then sets the terms from the same draws. A trusted one offers the
    // higher threat draw, and its support rolls on a stream of its own. A neutral one keeps the roll as it fell.
    // A recon, smuggling run, rescue, train job, air race and pirate's hire convert on their own dice, keeping every draw; a tip does last.
    private static Contract Roll(CareerDice dice, ulong careerSeed, int id, bool reach, Port port, int day, CareerTunes tunes, Standing? standing, Rivals? rivals)
    {
        int floor = tunes.ThreatFloorOf(port.Region);
        int low = dice.Range(0, floor, 5);
        int high = dice.Range(1, floor, 5);
        var employer = (EmployerKind)dice.Range(4, 0, (int)EmployerKind.Broker);
        var jobs = Enum.GetValues<JobType>().Where(j => j < JobType.Recon && CareerSorties.CanFly(port.World, j)).ToArray();
        IReadOnlyList<GeneratedStage> trainWorlds = port.Biome == null ? Array.Empty<GeneratedStage>() : TrainWorlds.WorldsOf(port.Biome);
        var job = CareerSorties.CanFly(port.World, JobType.Recon) && CareerDice.For(careerSeed, ReconStream, id).Unit(0) < tunes.Contracts.ReconChance ? JobType.Recon
            : employer == EmployerKind.Broker && CareerSorties.CanFly(port.World, JobType.Smuggling) && CareerDice.For(careerSeed, SmuggleStream, id).Unit(0) < tunes.Contracts.SmuggleChance
                ? JobType.Smuggling
                : CareerSorties.CanFly(port.World, JobType.Rescue) && CareerDice.For(careerSeed, RescueStream, id).Unit(0) < tunes.Contracts.RescueChance
                    ? JobType.Rescue
                    : trainWorlds.Count > 0 && CareerSorties.CanFly(port.World, JobType.TrainDefence)
                        && CareerDice.For(careerSeed, TrainDefenceStream, id).Unit(0) < tunes.Contracts.TrainDefenceChance
                        ? JobType.TrainDefence
                        : trainWorlds.Count > 0 && CareerSorties.CanFly(port.World, JobType.TrainAttack)
                            && CareerDice.For(careerSeed, TrainAttackStream, id).Unit(0) < tunes.Contracts.TrainAttackChance
                            ? JobType.TrainAttack
                            : JobOf(jobs, dice);
        int threat = reach ? Math.Max(low, high) : Math.Min(low, high);
        int expires = day + dice.Range(5, tunes.Contracts.MinExpiryDays, tunes.Contracts.MaxExpiryDays);
        ulong seed = dice.Next(6);

        // An air race pays only its purse, so it carries no fee, target, terms or betrayal; the world's owner hosts it.
        // A generated world's port races over a world some course was laid on, never one it rolls.
        var raceWorlds = port.Biome == null ? null : GeneratedRaceCourses.WorldsOf(port.Biome);
        if (job is not (JobType.Recon or JobType.Smuggling or JobType.Rescue or JobType.TrainDefence or JobType.TrainAttack)
            && (raceWorlds == null ? CareerSorties.CanFly(port.World, JobType.AirRace) : raceWorlds.Count > 0)
            && CareerDice.For(careerSeed, AirRaceStream, id).Unit(0) < tunes.Contracts.AirRaceChance)
        {
            var raced = raceWorlds?[CareerDice.For(seed, CareerSorties.RaceCourseStream).Range(0, 0, raceWorlds.Count - 1)];
            return Factions.Shipped.Assign(new Contract(id, JobType.AirRace, EmployerKind.Nation, threat, 0, day, expires, seed, port.World, Generated: raced), tunes, rivals);
        }

        if (Factions.Shipped.Offers(EmployerKind.Pirate, job) && CareerDice.For(careerSeed, PirateStream, id).Unit(0) < tunes.Contracts.PirateEmployerChance)
        {
            employer = EmployerKind.Pirate;
        }

        int FeeAt(int threat, double factor)
        {
            var (min, max) = tunes.Contracts.FeeBand(threat);
            return (int)Math.Round(dice.Range(2, min / 100, max / 100) * tunes.Contracts.FeeFactor(job) * factor * tunes.FeeScale, MidpointRounding.AwayFromZero) * 100;
        }

        var offer = Factions.Shipped.Assign(new Contract(id, job, employer, threat, FeeAt(threat, 1.0), day, expires, seed, port.World, Generated: WorldOf(port, job, seed, tunes)), tunes, rivals);
        int tier = standing?.TierOf(offer.EmployerFaction, tunes) ?? Standing.Neutral;
        var tips = CareerDice.For(careerSeed, TipStream, id);
        var loot = LootJobs.Where(j => (j != JobType.TrainAttack || trainWorlds.Count > 0) && CareerSorties.CanFly(port.World, j)).ToArray();
        bool tip = loot.Length > 0 && tips.Unit(0) >= tunes.Contracts.CommissionShares[tier];
        if (tip && !loot.Contains(job))
        {
            job = loot[tips.Range(1, 0, loot.Length - 1)];
            offer = Factions.Shipped.Assign(offer with { Job = job, Generated = WorldOf(port, job, seed, tunes) }, tunes, rivals);
            tier = standing?.TierOf(offer.EmployerFaction, tunes) ?? Standing.Neutral;
        }

        // The gang's talk names a depot, so a tip is about no set piece.
        offer = tip ? offer with { Generated = WorldOf(port, job, seed, tunes with { Contracts = tunes.Contracts with { SetPieceChance = 0 } }) } : offer;
        offer = offer with { DoubleCross = !tip && ContractModifiers.Crosses(offer, tier, tunes) };
        // A commission is as dangerous as its employer trusts the gang to be, on the same two draws.
        if (!tip && tunes.Contracts.CommissionThreats is { } bands)
        {
            (low, high) = (dice.Range(0, bands[tier].Min, bands[tier].Max), dice.Range(1, bands[tier].Min, bands[tier].Max));
            threat = reach ? Math.Max(low, high) : Math.Min(low, high);
        }

        bool trusted = !tip && tier >= Standing.Trusted;
        int offered = trusted ? Math.Max(low, high) : threat;
        bool treasure = tip && job is JobType.CargoRaid or JobType.ZeppelinAssault or JobType.TrainAttack
            && tips.Unit(2) < tunes.Contracts.TreasureChances[Math.Clamp(offered, 1, tunes.Contracts.TreasureChances.Count) - 1];
        return offer with
        {
            Threat = offered,
            Fee = tip ? 0 : FeeAt(offered, tunes.Contracts.StandingFeeFactors[tier]),
            Haul = tip ? FeeAt(offered, tunes.Contracts.HaulFactor) : 0,
            Treasure = treasure ? Treasure.Roll(seed, tunes) : null,
            Support = trusted && CareerDice.For(offer.Seed, Standing.SupportStream).Unit(0) < tunes.Contracts.SupportFlightChance,
        };
    }
}
