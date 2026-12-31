using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Generated;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// The gang's work, owned by <see cref="CareerState"/> as <c>Jobs</c>: the contract taken and its negotiation, and
/// the callouts that block it. Those are the pending events, base defences, the moneylender's collectors and event
/// sorties. The hub's day loop, <see cref="CareerState.Travel"/> and <see cref="CareerState.CompleteSortie"/> call its
/// steps in their own order; the event table and its draw are <see cref="CareerEvents"/>'.
/// </summary>
public sealed class Jobs
{
    /// <summary>The dice stream an event sortie's contract is rolled on, keyed by the day (B16).</summary>
    public const string EventSortieStream = "event-sortie";

    /// <summary>The stream a bailed-out wingman's fall behind the lines is drawn on, keyed by the contract's id and his crew id.</summary>
    public const string DownedStream = "rescue-downed";

    /// <summary>The stream deciding whether a bailed-out wingman is offered a rescue at all, keyed as <see cref="DownedStream"/>.</summary>
    public const string RescueOfferStream = "rescue-offered";

    private readonly CareerState _career;

    private readonly Dictionary<string, int> _warnings = new(StringComparer.Ordinal);

    internal Jobs(CareerState career) => _career = career;

    /// <summary>The day each faction a failed tip warned stands down again, by faction id.</summary>
    public IReadOnlyDictionary<string, int> Warnings => _warnings;

    /// <summary>The contract accepted and not yet flown, or null. The setter is the store's and the sortie's seam.</summary>
    public Contract? ActiveContract { get; internal set; }

    /// <summary>What each of the latest sorties cost in stock fired and repairs, oldest first: the whole an Expenses share is of.
    /// Air races settle apart and add none. Empty before the first; the setter is the store's seam.</summary>
    public IReadOnlyList<int> SortieCosts { get; internal set; } = Array.Empty<int>();

    /// <summary>The launch an Ironman career saved before its sortie's world loaded (phase 6 decision 18). Each seat's plane
    /// and flier carry every load fired and no damage taken: the failed sortie a quit or a crash comes to. The
    /// planes' launch damage is the save's own, since nothing writes the career in flight but the result, which clears
    /// this. Null with none; the setter is the store's and the sortie's seam.</summary>
    public IReadOnlyList<PlaneReport>? Launch { get; internal set; }

    /// <summary>The Legends mission (its <c>cm_sequence</c> position) a saved <see cref="Launch"/> flies (B11), null for a
    /// contract's. The setter is the store's and the sortie's seam.</summary>
    public int? LaunchLegends { get; internal set; }

    /// <summary>The port where raiders ambushed the last trip, its base defence not yet flown; null when
    /// none. While set, no contract is accepted, travel is refused and the skip stops at it. The setter
    /// is the store's, travel's and the base defence's seam.</summary>
    public Port? PendingDefence { get; internal set; }

    /// <summary>Who attacks in <see cref="PendingDefence"/>; <see cref="DefenceKind.Ambush"/> with none pending. Each kind
    /// seeds its contract on its own stream. The setter is the store's seam.</summary>
    public DefenceKind PendingDefenceKind { get; internal set; }

    /// <summary>What of the first missed instalment stands unpaid, 0 for none (living-sky decision 11): the debt warning. A second
    /// miss while it stands sends the collectors. It clears when the warning's payment is made, the debt is cleared
    /// or the collectors are beaten. The setter is the store's seam.</summary>
    public int MissedInstalment { get; internal set; }

    /// <summary>What paying the debt warning at once costs: <see cref="MissedInstalment"/> and the penalty; 0 with none.</summary>
    public int ArrearsDue => MissedInstalment > 0 ? MissedInstalment + Tunes.Contracts.ArrearsPenalty : 0;

    /// <summary>The event fired and not yet answered (<see cref="AnswerEvent"/>), or null. While set no contract is
    /// accepted, travel is refused, no day passes and the skip stops at it. The setter is the store's seam.</summary>
    public PendingEvent? PendingEvent { get; internal set; }

    /// <summary>The pending event's table entry, null with none pending.</summary>
    public GangEvent? PendingEventDef => CareerEvents.Shipped.Of(PendingEvent?.Id);

    /// <summary>The day the last event fired, null before any; none fires within <see cref="ContractTunes.EventCooldownDays"/>
    /// of it. The setter is the store's seam.</summary>
    public int? LastEventDay { get; internal set; }

    /// <summary>The sortie an answered event asked for and nobody has flown yet, or null; a later one replaces it. It waits
    /// on nothing: <see cref="TakeEventSortie"/> flies it, and the camera plane rides the next contract taken that is neither a unique nor an air race. The setter is the store's seam.</summary>
    public EventSortieKind? PendingEventSortie { get; internal set; }

    /// <summary>The crew ids a pending pilot duel or mutiny flies against the gang: the duel's quarrelling pilot, or the
    /// mutiny's angry members. Those are taken at the answer, at most <see cref="ContractTunes.MutinyDeserters"/>. The setter is the store's seam.</summary>
    public IReadOnlyList<int> EventSortieCrew { get; internal set; } = Array.Empty<int>();

    /// <summary>The Instant Action presets whose unique contract the gang has taken, each offered no more (<see cref="UniqueContracts"/>).
    /// Taking one flies it, whatever comes of the sortie. The setter is the store's seam.</summary>
    public IReadOnlyCollection<int> FlownPresets { get; internal set; } = Array.Empty<int>();

    /// <summary>The scenario ids whose unique contract the gang has taken, as <see cref="FlownPresets"/>. The setter is the store's seam.</summary>
    public IReadOnlyCollection<string> FlownScenarios { get; internal set; } = Array.Empty<string>();

    /// <summary>The contract a flight check flies for <see cref="PendingEventSortie"/>, at the moored port's threat floor and
    /// world. The duel flies a duel and the mutiny a patrol. The merchant is a client defence for its fee or a cargo raid on the
    /// port's owner. The hunters are a base defence against a security company. A generated world's port flies its world.
    /// Null for none, the camera plane, or no rebel left.</summary>
    public Contract? EventSortieContract
    {
        get
        {
            if (PendingEventSortie is not { } kind || kind == EventSortieKind.CameraPlane
                || (kind is EventSortieKind.PilotDuel or EventSortieKind.Mutiny && RebelsFor(kind).Count == 0))
            {
                return null;
            }

            var moored = _career.Voyage.Moored;
            int day = _career.Day;
            var dice = CareerDice.For(_career.Seed, EventSortieStream, day);
            int threat = Tunes.ThreatFloorOf(moored.Region);
            var hunters = Factions.Shipped.All.Where(f => f.Kind == FactionKind.SecurityCompany && f.Id != moored.Nation).ToList();
            var (job, employer, target) = kind switch
            {
                EventSortieKind.PilotDuel => (JobType.Duel, null, null),
                EventSortieKind.MerchantDefence => (JobType.ClientDefence, moored.Nation, null),
                EventSortieKind.MerchantRaid => (JobType.CargoRaid, null, moored.Nation),
                EventSortieKind.Mutiny => (JobType.Patrol, null, null),
                _ => (JobType.Defence, (string?)null, hunters.Count == 0 ? null : hunters[dice.Range(1, 0, hunters.Count - 1)].Id),
            };
            int fee = kind == EventSortieKind.MerchantDefence
                ? (int)Math.Round(Tunes.Contracts.FeeBand(threat).Min * Tunes.Contracts.MerchantFeeShare * Tunes.FeeScale, MidpointRounding.AwayFromZero)
                : 0;
            ulong seed = dice.Next(0);
            return new Contract(0, job, EmployerKind.Militia, threat, fee, day, day, seed, moored.World,
                EmployerFaction: employer, TargetFaction: target, Event: kind, Generated: moored.StageFor(seed, Tunes));
        }
    }

    /// <summary>The members flying against the gang on the active pilot duel or mutiny, each in the gang plane it takes; empty
    /// on any other contract. The flight check seats neither them nor their planes.</summary>
    public IReadOnlyList<(CrewMember Member, int Plane)> EventRebels => RebelsFor(ActiveContract?.Event);

    /// <summary>The pending base defence as the contract a flight check flies (zeppelin-travel decision 16): no fee, the
    /// destination's threat floor, its world. It names no employer or target faction, and its employer
    /// kind is never read. Its seed is on the kind's own stream, a crossing's and an overland ambush's on the ambush's. At a generated
    /// world's port it flies that world; a crossing flies an open-sea world (<see cref="CareerSorties.OpenSeaWorld"/>). An overland
    /// ambush flies the region's biome drawn on <see cref="CareerSorties.OverlandStream"/>. Null with none pending.</summary>
    public Contract? DefenceContract => PendingDefence is { } port
        && CareerDice.For(_career.Seed, PendingDefenceKind switch { DefenceKind.Ambush or DefenceKind.Crossing or DefenceKind.Overland => "defence", DefenceKind.Collectors => "collectors", _ => "hunt" }, _career.Day).Next(0) is var seed
        && (PendingDefenceKind switch
        {
            DefenceKind.Crossing => (CareerSorties.OpenSeaWorld(seed), (GeneratedStage?)null),
            DefenceKind.Overland when CareerPorts.BiomeOf(port.Region) is { } ground => (ground.World, ground.StageFor(seed, Tunes, CareerSorties.OverlandStream)),
            _ => (port.World, port.StageFor(seed, Tunes)),
        }) is var (world, stage)
        ? new Contract(0, JobType.Defence, EmployerKind.Militia, Tunes.ThreatFloorOf(port.Region), 0, _career.Day, _career.Day, seed, world, Generated: stage,
            OnTheWay: PendingDefenceKind is DefenceKind.Crossing or DefenceKind.Overland ? PendingDefenceKind : null)
        : null;

    /// <summary>Whether the active contract can be flown now: a plane can fly and <see cref="CaptainMayFly"/>.</summary>
    public bool CanFlyContract => ActiveContract != null && _career.AnyPlaneCanFly && CaptainMayFly;

    /// <summary>Whether the captain may fly the active contract: fit, or hurt on a base defence. An attack on the zeppelin
    /// holds the days the captain heals in, so it cannot wait for a fit captain.</summary>
    public bool CaptainMayFly => _career.Hands.Captain.IsFit || ActiveContract?.Job == JobType.Defence;

    /// <summary>The most hidden items the board may reveal, <see cref="CareerTunes.RevealAll"/> or
    /// near it for all; a contract's own count goes through <see cref="Reveals"/>.</summary>
    public int RevealCap => Reveals(CareerTunes.RevealAll);

    /// <summary>The most an air race may take as its stake: the cash on hand, never over <see cref="ContractTunes.AirRaceMaxStake"/>.</summary>
    public int MaxStake => Math.Max(0, Math.Min(_career.Ledger.Cash, Tunes.Contracts.AirRaceMaxStake));

    private CareerTunes Tunes => _career.Tunes;

    /// <summary>The points <paramref name="contract"/> offers: the radio room's plus its employer's tier's
    /// <see cref="ContractTunes.StandingNegotiationPoints"/>, never below none.</summary>
    public int NegotiationPointsFor(Contract contract) =>
        Math.Max(0, _career.Zeppelin.NegotiationPoints + Tunes.Contracts.StandingNegotiationPoints[_career.Standing.TierOf((contract ?? throw new ArgumentNullException(nameof(contract))).Sponsor, Tunes)]);

    /// <summary><paramref name="contract"/> as it would fly today: a tip on a target an earlier failed tip still has on guard is
    /// <see cref="Contract.Warned"/>. Paid work is never, since its employer planned it. A new gang's employer keeps faith
    /// for the captain's first <see cref="ContractTunes.DoubleCrossGraceSorties"/> sorties.</summary>
    public Contract AsFlown(Contract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        contract = contract with { DoubleCross = contract.DoubleCross && _career.Hands.Captain.Sorties >= Tunes.Contracts.DoubleCrossGraceSorties };
        return contract is { Tip: true, TargetFaction: { } target } && _warnings.TryGetValue(target, out int until) && until > _career.Day ? contract with { Warned = true } : contract;
    }

    /// <summary>How many of a contract's <paramref name="hidden"/> items the board reveals. A fit
    /// operator of full skill reaches the room's reveal, a weaker one the tunes' cut less.</summary>
    public int Reveals(int hidden)
    {
        if (!_career.Hands.RadioOperatorAboard)
        {
            return 0;
        }

        int shown = Math.Min(Math.Max(0, hidden), _career.Zeppelin.AtLevel(Tunes.RadioRoomReveals, ZeppelinModule.RadioRoom));
        return _career.Hands.RadioOperatorSkill >= Tunes.RadioOperatorFullSkill ? shown : Math.Max(0, shown - Tunes.Contracts.WeakOperatorRevealCut);
    }

    /// <summary>Takes offer <paramref name="id"/> off the moored board as the active contract. Refused
    /// while another contract is active, a base defence or an event is pending, a <see cref="Spoils.PrizePending"/>, a Legends act
    /// runs, or the career is <see cref="CareerState.Finished"/>.</summary>
    public Contract? Accept(int id)
    {
        if (_career.Finished || ActiveContract != null || PendingDefence != null || PendingEvent != null || _career.Spoils.PrizePending
            || _career.Legends.Running != null)
        {
            return null;
        }

        ActiveContract = _career.Voyage.Board.Accept(id) is { } taken ? AsFlown(taken) : null;
        if (ActiveContract != null)
        {
            _career.Hands.Sabotage(ActiveContract);
        }

        // The port's own broker passes on a broker's commission, and answers for it.
        if (ActiveContract is { Employer: EmployerKind.Broker, Tip: false, Unique: false, Downed: null, Job: not JobType.AirRace })
        {
            ActiveContract = ActiveContract with { Broker = ActiveContract.Broker ?? _career.Broker.At(_career.Voyage.Moored).FirstOrDefault(b => b.Port != null)?.Id };
        }

        if (ActiveContract?.Preset is { } preset)
        {
            FlownPresets = FlownPresets.Append(preset).ToArray();
        }

        // The hash too, so a copy of a flown file under another id is not offered and paid again.
        if (ActiveContract?.Scenario is { } scenario)
        {
            FlownScenarios = FlownScenarios.Append(scenario).Concat(ActiveContract.ScenarioHash is { } hash ? new[] { hash } : Array.Empty<string>()).ToArray();
        }

        // B16: the studio's camera plane rides the next contract taken. A unique flies as set up and an air race never
        // reaches the director, so the plane waits for an ordinary one.
        if (ActiveContract is { Unique: false, Job: not JobType.AirRace } && PendingEventSortie == EventSortieKind.CameraPlane)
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
        int points = _career.Voyage.Board.Offers.FirstOrDefault(c => c.Id == id) is { } offer ? NegotiationPointsFor(offer) : 0;
        bool inRange = new[] { terms.Fee, terms.Salvage, terms.Expenses, terms.NoQuestions }.All(t => t >= 0 && t <= points);
        if (!inRange || terms.Points > points || Accept(id) is not { } contract)
        {
            return null;
        }

        ActiveContract = contract with { Terms = terms };
        return ActiveContract;
    }

    /// <summary>Puts <paramref name="stake"/> on the active air race, which its settlement takes. False, changing nothing, with no
    /// air race active or a stake outside 1 to <see cref="MaxStake"/>.</summary>
    public bool PlaceStake(int stake)
    {
        if (ActiveContract is not { Job: JobType.AirRace } race || stake < 1 || stake > MaxStake)
        {
            return false;
        }

        ActiveContract = race with { Stake = stake };
        return true;
    }

    /// <summary>Drops the active contract, which pays nothing. A base defence dropped is conceded, lost
    /// as a flown one is, the hunters' fight too. An event sortie dropped leaves its slot and owes nobody. A board
    /// contract dropped costs its employer's standing (<see cref="Standing.Abandon"/>), an air race none. Any but an air race costs
    /// the crew <see cref="CrewTunes.MoraleAbandoned"/> (G86).</summary>
    public void AbandonContract()
    {
        if (ActiveContract is { Job: not JobType.AirRace })
        {
            _career.Hands.ShakeCrew(-Tunes.Crew.MoraleAbandoned, MoraleCause.Abandoned);
        }

        if (ActiveContract?.Job == JobType.Defence)
        {
            EndDefence(lost: true, gasbagsLost: 0);
        }

        if (ActiveContract?.Event is { } kind && kind != EventSortieKind.CameraPlane)
        {
            ClearEventSortie();
        }
        else if (ActiveContract is { Job: not JobType.AirRace })
        {
            // An air race's owner hosts it and employs nobody.
            _career.Standing.Abandon(ActiveContract, Tunes);
        }

        ActiveContract = null;
        LoseUnrescued();
    }

    /// <summary>Settles <paramref name="contract"/>'s rescues once flown. A won rescue's wingman returns to the roster. Each wingman
    /// of <paramref name="result"/> who bailed out of a crashed plane and is still on the crew is then down behind the lines.
    /// Their share <see cref="ContractTunes.RescueOfferChance"/> get a no-fee rescue on the moored board, seeded on <see cref="DownedStream"/>;
    /// the day's sweep loses the rest. Neither a base defence, an event sortie nor a world offering no rescue downs one. The ids
    /// downed with a rescue, and those without.</summary>
    public (List<int> Downed, List<int> Lost) SettleRescues(Contract contract, SortieResult result)
    {
        if (contract.Downed is { } rescued && result.PrimaryMet && _career.Hands.Member(rescued) is { } back)
        {
            back.Downed = false;
        }

        var (downed, lost) = (new List<int>(), new List<int>());
        if (contract.Event != null || contract.Job == JobType.Defence || !CareerSorties.CanFly(contract.Chapter, JobType.Rescue))
        {
            return (downed, lost);
        }

        foreach (var report in result.Planes.Where(r => r is { Bailed: true, Crashed: true, Guest: null, Pilot: not null }))
        {
            if (_career.Hands.Member(report.Pilot!.Value) is not { IsPilot: true, Downed: false } member)
            {
                continue;
            }

            member.Downed = true;
            if (CareerDice.For(_career.Seed, RescueOfferStream, contract.Id, member.Id).Unit(0) >= Tunes.Contracts.RescueOfferChance)
            {
                // No rescue: the day's sweep loses him.
                Log.Info("core", $"career: {member.Name} (crew {member.Id}) bailed out behind the lines, no rescue offered");
                lost.Add(member.Id);
                continue;
            }

            int day = _career.Day + Tunes.Contracts.SortieDays;
            // The moored port's own board, which an ambushed trip's empty one would drop. The id only keeps the offer unique.
            _career.Voyage.PortAt(_career.Voyage.Moored.Id)!.Board.Post(new Contract(ContractBoard.DownedIdBase - member.Id, JobType.Rescue, contract.Employer, contract.Threat,
                0, day, day + Tunes.Contracts.RescueExpiryDays, CareerDice.For(_career.Seed, DownedStream, contract.Id, member.Id).Next(1), contract.Chapter,
                Generated: contract.Generated, Downed: member.Id));
            Log.Info("core", $"career: {member.Name} (crew {member.Id}) bailed out behind the lines, a rescue posted until day {day + Tunes.Contracts.RescueExpiryDays}");
            downed.Add(member.Id);
        }

        return (downed, lost);
    }

    /// <summary>Each downed wingman whose rescue is neither on a board nor taken leaves the crew: never offered, expired, given up or
    /// failed. A rescue offered more than <see cref="ContractTunes.RescueMaxDays"/> ago is withdrawn first, taken or not.
    /// The ids lost.</summary>
    public List<int> LoseUnrescued()
    {
        // OfferedOn is the day he went down, so a save holds the deadline with no key of its own.
        bool Late(Contract? c) => c is { Downed: not null } && _career.Day > c.OfferedOn + Tunes.Contracts.RescueMaxDays;
        foreach (var board in _career.Voyage.Ports.Select(p => p.Board))
        {
            foreach (var offer in board.Offers.Where(Late).ToList())
            {
                board.Accept(offer.Id);
            }
        }

        if (Late(ActiveContract))
        {
            (ActiveContract, Launch, LaunchLegends) = (null, null, null);
        }

        var waiting = _career.Voyage.Ports.SelectMany(p => p.Board.Offers).Append(ActiveContract).Select(c => c?.Downed).OfType<int>().ToHashSet();
        var lost = _career.Hands.Crew.Where(c => c.Downed && !waiting.Contains(c.Id)).Select(c => c.Id).ToList();
        foreach (int id in lost)
        {
            Log.Info("core", $"career: downed wingman crew {id} is not rescued and leaves the crew");
            _career.Hands.Dismiss(id);
        }

        return lost;
    }

    /// <summary>Saves <paramref name="order"/>'s seats as <see cref="Launch"/>, the order being the active contract's, or
    /// Legends mission <paramref name="legends"/>'s with its loads (C22). False, changing nothing, outside Ironman or with
    /// neither.</summary>
    public bool MarkLaunch(SortieOrder order, int? legends = null)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (!_career.Options.Ironman || (legends == null && ActiveContract == null))
        {
            return false;
        }

        LaunchLegends = legends;

        Launch = order.Flown.Select((s, i) => new PlaneReport
        {
            Plane = s.Plane,
            Pilot = i < order.Seats.Count ? s.Pilot.Id : null,
            RoundsFired = s.Guns.OfType<GunLoad>().GroupBy(g => g.Line).ToDictionary(g => g.Key, g => g.Sum(l => l.Rounds)),
            RocketsFired = s.Pylons.OfType<RocketLoad>().GroupBy(r => r.Weapon, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Sum(r => r.Rockets), StringComparer.Ordinal),
        }).ToList();
        return true;
    }

    /// <summary>Saves a Legends mission's <paramref name="seats"/> as <see cref="Launch"/> under Ironman, as
    /// <see cref="MarkLaunch(SortieOrder)"/> does a contract's. False, changing nothing, outside Ironman.</summary>
    public bool MarkLaunch(int seq, Spec.CareerSortieSpec seats)
    {
        if (!_career.Options.Ironman)
        {
            return false;
        }

        // No loads counted: these seats fly slug (no price) and no rockets; the act's mission page saves its order's instead.
        Launch = (seats.Seats ?? Array.Empty<Spec.CareerSeatSpec>()).Select(s => new PlaneReport { Plane = s.Plane, Pilot = s.Pilot?.Id }).ToList();
        LaunchLegends = seq;
        return true;
    }

    /// <summary>Drops a saved <see cref="Launch"/> whose sortie never flew: its world failed to build.</summary>
    public void DropLaunch() => (Launch, LaunchLegends) = (null, null);

    /// <summary>The ending a sortie of this career stands on. With a <see cref="Launch"/> saved, a quit is its failure (phase
    /// 6 decision 18): a pause-menu quit comes to what a crash does. Any other ending stands as flown.</summary>
    public SortieEnding Counted(SortieEnding ending)
    {
        ArgumentNullException.ThrowIfNull(ending);
        return ending.Quit && LaunchFailure() is { } failed
            ? ending with { PrimaryMet = false, Met = Array.Empty<MissionObjective>(), Result = failed }
            : ending;
    }

    /// <summary>Settles a saved <see cref="Launch"/> through <see cref="CareerState.CompleteSortie"/>, which clears it. It is a
    /// failed sortie: no fee, the contract lost, every load spent, no new damage, nobody hurt. Null with none saved; with
    /// no contract taken it only clears. A Legends launch settles as its failed mission instead.</summary>
    public SortieOutcome? SettleLaunch()
    {
        if (LaunchLegends != null && LaunchFailure() is { } lost)
        {
            return _career.CompleteLegendsMission(met: false, flown: lost)?.Flown;
        }

        if (LaunchFailure() is not { } failed || ActiveContract == null)
        {
            Launch = null;
            return null;
        }

        return _career.CompleteSortie(failed);
    }

    /// <summary>Takes the pending base defence (<see cref="DefenceContract"/>) as the active contract, so
    /// the flight check flies it; the one taken already answers again. Null with none pending or the career <see cref="CareerState.Finished"/>.</summary>
    public Contract? TakeDefence()
    {
        if (_career.Finished)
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
    /// it; the one taken already answers again. Null while another contract, a base defence or an event waits, a Legends act runs,
    /// the career is <see cref="CareerState.Finished"/>, or for the camera plane. A duel or mutiny with nobody left to fly is dropped.</summary>
    public Contract? TakeEventSortie()
    {
        if (_career.Finished || PendingDefence != null || PendingEvent != null || _career.Legends.Running != null || _career.Voyage.Held != null)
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

    /// <summary>Answers the pending event with choice <paramref name="choice"/> and applies its <see cref="EventChoice"/>. Cash and
    /// debt go on event ledger lines, a cost charged as a bill. Then come morale, standing, heat, fame and the grudge. Last come
    /// its member leaving, a hand joining while the quarters have room, the gas cells and the event sortie. The debt
    /// warning's payment comes when cash covers <see cref="ArrearsDue"/>. Null, changing nothing, with no event pending, no such
    /// choice or the career <see cref="CareerState.Finished"/>.</summary>
    public EventChoice? AnswerEvent(int choice)
    {
        if (_career.Finished || PendingEvent is not { } pending || PendingEventDef is not { } ev || choice < 0 || choice >= ev.Choices.Count)
        {
            return null;
        }

        var (ledger, hands, day) = (_career.Ledger, _career.Hands, _career.Day);
        var pick = ev.Choices[choice];
        var member = hands.Member(pending.Crew);
        string note = "event " + ev.Id;
        PendingEvent = null;
        if (pick.Cash > 0)
        {
            ledger.Earn(day, LedgerCategory.Event, pick.Cash, note);
        }

        ledger.Charge(day, LedgerCategory.Event, -pick.Cash, note);
        ledger.Owe(day, LedgerCategory.Event, pick.Debt, note);
        if (member != null)
        {
            member.MoveMorale(pick.Morale, MoraleCause.Event);
        }

        hands.ShakeCrew(pick.CrewMorale, MoraleCause.Event);
        _career.Standing.Change(pending.Faction, pick.Standing);
        _career.Notoriety.Add(pick.Heat);
        if (ev.When.OnTrail)
        {
            _career.Notoriety.LoseTrail();
        }

        _career.Notoriety.Fame = Math.Max(0, _career.Notoriety.Fame + pick.Fame);
        if (_career.Rivals.Of(pending.Rival) is { } rival)
        {
            rival.Grudge += pick.Grudge;
        }

        if (pick.Leaves && member != null && hands.Dismiss(member.Id))
        {
            ledger.Earn(day, LedgerCategory.Event, 0, FormattableString.Invariant($"{member.Name} left the crew at {_career.Voyage.Moored.Name}"));
        }

        if (pick.Joins is { } role && !hands.QuartersFull)
        {
            var hand = hands.Enlist(CrewMember.Roll(role, CareerDice.For(_career.Seed, "event-crew", day), Tunes.RecruitSkill, Tunes, taken: hands.Names));
            ledger.Earn(day, LedgerCategory.Event, 0, FormattableString.Invariant($"{hand.Name} joined the crew at {_career.Voyage.Moored.Name}"));
        }

        if (pick.WreckCells)
        {
            _career.Zeppelin.WreckGasCells();
        }

        if (pick.SellTreasure)
        {
            _career.Spoils.SellTreasure(pending);
        }

        if (pick.Letter)
        {
            _career.Marque.Patron = ev.Id == CareerEvents.LetterOffer ? pending.Faction : null;
        }

        if (pick.Service)
        {
            _career.Marque.Patron = ev.Id == CareerEvents.ServiceEnd ? null : pending.Faction;
            if (ev.Id != CareerEvents.ServiceEnd)
            {
                _career.Service.Begin();
            }
        }

        PendingEventSortie = pick.Sortie ?? PendingEventSortie;
        if (pick.Sortie is { } asked)
        {
            // B16: who flies against the gang, fixed at the answer.
            EventSortieCrew = asked switch
            {
                EventSortieKind.PilotDuel when member != null => new[] { member.Id },
                EventSortieKind.Mutiny => hands.AngryCrew.Take(Tunes.Contracts.MutinyDeserters).Select(c => c.Id).ToArray(),
                _ => Array.Empty<int>(),
            };
        }

        if (pick.PayArrears && ArrearsDue > 0 && ledger.CanAfford(ArrearsDue))
        {
            ledger.TrySpend(day, LedgerCategory.Event, Tunes.Contracts.ArrearsPenalty, "the moneylender's penalty");
            ledger.PayDebt(day, MissedInstalment, "the missed instalment");
            MissedInstalment = 0;
        }

        return pick;
    }

    /// <summary>Keeps <paramref name="grid"/> on the active contract's generated world, its briefing's first solve
    /// (PLAN-generated-worlds decision 2), so the flight and every later briefing lay that grid. False, changing nothing, without such a world
    /// or once one is kept.</summary>
    public bool KeepGrid(SavedGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (ActiveContract?.Generated is not { Grid: null } stage)
        {
            return false;
        }

        ActiveContract = ActiveContract with { Generated = stage with { Grid = grid } };
        return true;
    }

    /// <summary>Warns a flown tip's target when it failed, for <see cref="ContractTunes.WarnedDays"/>, and ends its warning when it
    /// was met. The day the warning ends, or null with none given.</summary>
    internal int? WeighWarning(Contract contract, bool met)
    {
        if (contract is not { Tip: true, TargetFaction: { } target })
        {
            return null;
        }

        if (met)
        {
            _warnings.Remove(target);
            return null;
        }

        return _warnings[target] = _career.Day + Tunes.Contracts.WarnedDays;
    }

    /// <summary>Restores a saved warning; the store's seam.</summary>
    internal void RestoreWarning(string faction, int until) => _warnings[faction] = until;

    /// <summary>Clears the pending base defence. A lost one is plundered of <see cref="ContractTunes.DefencePlunderShare"/>
    /// of the cash and wrecks the gas cells (zeppelin-travel decision 17). A won one wrecks them when any gas bag fell (zeppelin-travel decision 22).
    /// The collectors beaten clear the debt warning; the collectors winning with the hull down finish the career (living-sky decision 4).</summary>
    internal (int Plunder, bool CellsWrecked) EndDefence(bool lost, int gasbagsLost, bool hullLost = false)
    {
        string at = PendingDefence?.Name ?? _career.Voyage.Moored.Name;
        bool collectors = PendingDefenceKind == DefenceKind.Collectors;
        PendingDefence = null;
        PendingDefenceKind = DefenceKind.Ambush;
        MissedInstalment = collectors && !lost ? 0 : MissedInstalment;
        if (collectors && lost && hullLost)
        {
            _career.Finished = true;
            return (0, false);
        }

        int plunder = lost ? (int)Math.Round(_career.Ledger.Cash * Tunes.Contracts.DefencePlunderShare, MidpointRounding.AwayFromZero) : 0;
        if (plunder > 0)
        {
            _career.Pay(LedgerCategory.Plunder, plunder, "raiders at " + at);
        }

        bool cells = lost || gasbagsLost > 0;
        if (cells)
        {
            _career.Zeppelin.WreckGasCells();
        }

        return (plunder, cells);
    }

    /// <summary>The week's debt service (living-sky decision 11). A first short instalment stands as the warning and raises its event
    /// unless another waits; a second while it stands sends the collectors. A cleared debt clears it.</summary>
    internal void WeighDebt(int missed)
    {
        if (_career.Ledger.Debt == 0 || !Tunes.Contracts.Collectors)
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
                Raise(new PendingEvent(CareerEvents.DebtWarning, _career.Day));
                LastEventDay = _career.Day;
            }
        }
    }

    /// <summary>A base defence of <paramref name="kind"/> at the mooring, unless one is pending or being flown. A running
    /// Legends act holds it instead (<see cref="Legends.Hold(DefenceKind)"/>).</summary>
    internal void RaiseDefence(DefenceKind kind)
    {
        if (!_career.Legends.Hold(kind) && PendingDefence == null && ActiveContract?.Job != JobType.Defence)
        {
            PendingDefence = _career.Voyage.Moored;
            PendingDefenceKind = kind;
        }
    }

    /// <summary>An agreement's offer, else a treasure's buyer, else an event of <paramref name="trigger"/>, fires. None does while one waits or is held, or within the cooldown.</summary>
    internal void RollEvent(EventTrigger trigger)
    {
        if (PendingEvent != null || _career.Legends.HeldEvent != null || (LastEventDay is { } last && _career.Day - last < Tunes.Contracts.EventCooldownDays))
        {
            return;
        }

        var fired = _career.Marque.Offer(trigger) ?? _career.Spoils.FindBuyer(trigger) ?? CareerEvents.Shipped.Roll(_career, trigger);
        Raise(fired);
        LastEventDay = fired != null ? _career.Day : LastEventDay;
    }

    /// <summary><paramref name="ev"/> waits for its answer unless another waits, or a running Legends act holds it.</summary>
    internal void Raise(PendingEvent? ev)
    {
        if (!_career.Legends.Hold(ev))
        {
            PendingEvent ??= ev;
        }
    }

    /// <summary>B16: the event sortie's slot emptied, once flown, declined or spent on a contract.</summary>
    internal void ClearEventSortie()
    {
        PendingEventSortie = null;
        EventSortieCrew = Array.Empty<int>();
    }

    /// <summary>A pilot duel's opponent keeps their place: beaten, their morale falls, winning it rises. A mutiny's deserters leave
    /// the crew. Downed, the plane already a wreck, each dies or, bailed out, goes to the brig while it has room. Still up, they
    /// get away with the plane.</summary>
    internal List<TraitorOutcome> SettleRebels(Contract contract, List<(RebelReport Report, PlaneInstance Plane, CrewMember? Member)> rebels)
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
                member.MoveMorale(report.Downed ? Tunes.Contracts.DuelBeatenMorale : Tunes.Contracts.DuelWonMorale, report.Downed ? MoraleCause.DuelLost : MoraleCause.DuelWon);
                continue;
            }

            _career.Hands.Dismiss(member.Id);
            if (!report.Downed)
            {
                _career.RemovePlane(plane);
                fates.Add(new TraitorOutcome(member, AceFate.Escaped));
            }
            else if (report.Bailed && _career.Spoils.Captives.Count < _career.Zeppelin.BrigCap)
            {
                ulong seed = CareerDice.For(_career.Seed, Captive.Stream, _career.Day, -3, member.Id).Next(0);
                _career.Spoils.Imprison(new Captive(seed, CaptiveRank.Pilot, Tunes.CaptivePilotRansom * Math.Max(1, contract.Threat), AceName: member.Name, File: member.File,
                    Hand: member.Person == null ? null : member.AsPrisoner(Tunes)));
                fates.Add(new TraitorOutcome(member, AceFate.Captured));
            }
            else
            {
                fates.Add(new TraitorOutcome(member, AceFate.Killed));
            }
        }

        return fates;
    }

    private SortieResult? LaunchFailure() => Launch is { } seats ? new SortieResult { PrimaryMet = false, Planes = seats.ToList() } : null;

    // The fit members of EventSortieCrew who fly against the gang on a duel or mutiny of kind, each in a plane that can fly. A rebel
    // takes the plane they last flew, else the last one free. The captain's last plane, or the first, is never taken.
    private List<(CrewMember Member, int Plane)> RebelsFor(EventSortieKind? kind)
    {
        var rebels = new List<(CrewMember, int)>();
        if (kind is not (EventSortieKind.PilotDuel or EventSortieKind.Mutiny))
        {
            return rebels;
        }

        var planes = _career.Planes;
        bool Flew(int plane, int crew) => _career.LastPairing.TryGetValue(planes[plane].Build.Name, out int id) && id == crew;
        var free = Enumerable.Range(0, planes.Count).Where(i => planes[i].CanFly).OrderBy(i => Flew(i, _career.Hands.Captain.Id) ? 0 : 1).ToList();
        foreach (var member in EventSortieCrew.Select(id => _career.Hands.Member(id)).OfType<CrewMember>().Where(c => c.IsFit))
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
}
