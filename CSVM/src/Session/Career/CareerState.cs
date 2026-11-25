using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;

namespace CSVM.Session.Career;

/// <summary>
/// One career's whole state, engine-free: the calendar, the ledger, the gang's planes, the hold,
/// the port's shelf, recruits and board, and the contract taken. Every operation that passes time goes
/// through <see cref="AdvanceDays"/>, so paydays, restocks and board refreshes cannot be skipped.
/// Nothing in flight reads this; a sortie gets a mission spec and hands back a result.
/// </summary>
public sealed class CareerState
{
    private readonly List<PlaneInstance> _planes = new();
    private readonly List<CrewMember> _crew = new();

    private CareerState(string name, ulong seed, Ledger ledger)
    {
        Name = name;
        Seed = seed;
        Ledger = ledger;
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

    /// <summary>The sum of the crew's weekly wages, which each payday charges.</summary>
    public int WageBill => _crew.Sum(c => c.Wage);

    public Hold Hold { get; } = new();

    public PortShelf Shelf { get; } = new();

    /// <summary>This week's candidates for hire.</summary>
    public RecruitPool Recruits { get; } = new();

    public ContractBoard Board { get; } = new();

    /// <summary>The contract accepted and not yet flown, or null.</summary>
    public Contract? ActiveContract { get; private set; }

    /// <summary>The week number, which keys the shelf's stock.</summary>
    public int Week => Day / CareerTunes.DaysPerWeek;

    /// <summary>The next payday's day number.</summary>
    public int NextPayday => (Week + 1) * CareerTunes.DaysPerWeek;

    /// <summary>Whether any plane of the gang can fly a sortie.</summary>
    public bool AnyPlaneCanFly => _planes.Any(p => p.CanFly);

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
        state.Shelf.Restock(seed, 0, tunes);
        state.Recruits.Restock(seed, 0, tunes);
        state.Board.Refresh(seed, 0, tunes);
        return state;
    }

    /// <summary>A starting plane of <paramref name="airframe"/>, the <paramref name="index"/>-th of
    /// the gang: the airframe's stock armour spread evenly over its zones and the middle engine. Its
    /// guns and name come from <paramref name="fit"/>, the airframe's stock loadout, where given.</summary>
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
        CustomPlaneBuild.LoadStockWeapons(def, fit);
        return def;
    }

    /// <summary>Passes <paramref name="days"/> days. Each day refreshes the board; each payday
    /// charges wages, upkeep and the debt, then restocks the shelf and the recruit pool.</summary>
    public void AdvanceDays(int days)
    {
        for (int i = 0; i < days; i++)
        {
            Day++;
            Board.Refresh(Seed, Day, Tunes);
            if (Day % CareerTunes.DaysPerWeek == 0)
            {
                Payday();
            }
        }
    }

    /// <summary>Repairs plane <paramref name="index"/> fully: pays the quote and passes its days.
    /// Refused when there is nothing to repair, or cash cannot cover it while another plane flies.
    /// A grounded gang repairs on credit: the moneylender pays the shortfall and adds it to the debt.</summary>
    public bool Repair(int index)
    {
        var plane = _planes[index];
        var quote = plane.QuoteRepair(Tunes);
        if (quote.IsNothing)
        {
            return false;
        }

        if (Ledger.CanAfford(quote.Cost))
        {
            Ledger.TrySpend(Day, LedgerCategory.Repair, quote.Cost, plane.Build.Name);
        }
        else if (!AnyPlaneCanFly)
        {
            Ledger.Charge(Day, LedgerCategory.Repair, quote.Cost, plane.Build.Name);
        }
        else
        {
            return false;
        }

        plane.Repair();
        AdvanceDays(quote.Days);
        return true;
    }

    /// <summary>Takes offer <paramref name="id"/> off the board as the active contract. Refused
    /// while another contract is active.</summary>
    public Contract? Accept(int id)
    {
        if (ActiveContract != null)
        {
            return null;
        }

        ActiveContract = Board.Accept(id);
        return ActiveContract;
    }

    /// <summary>Drops the active contract, which pays nothing.</summary>
    public void AbandonContract() => ActiveContract = null;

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

    /// <summary>Takes the member with <paramref name="id"/> off the crew. The captain never leaves.</summary>
    public bool Dismiss(int id) => _crew.RemoveAll(c => c.Id == id && c.Role != CrewRole.Captain) > 0;

    /// <summary>Hires <paramref name="candidate"/>, one of <see cref="Recruits"/>' candidates, at
    /// once and for nothing; the wage runs from the next payday. Null when it is not on offer.</summary>
    public CrewMember? Hire(CrewMember candidate) =>
        candidate != null && Recruits.Take(candidate) ? Enlist(candidate) : null;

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
        foreach (var report in result.Planes)
        {
            var member = pilotByPlane.TryGetValue(report.Plane, out int id) ? _crew.Find(c => c.Id == id) : null;
            if (member == null || member.IsGroundCrew)
            {
                continue;
            }

            member.Sorties++;
            member.Kills += report.Kills;
            if (member.IsPilot)
            {
                member.Experience += Tunes.ExperiencePerSortie + (Tunes.ExperiencePerKill * report.Kills);
            }
        }
    }

    /// <summary>Raises pilot <paramref name="id"/>'s <paramref name="skill"/> by one point, paying
    /// the tunes' cost for its current rating out of banked experience. Refused for anyone but a
    /// pilot, a skill already at <see cref="CrewMember.MaxSkill"/>, or too little experience.</summary>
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

        pilot.Experience -= cost;
        pilot[skill]++;
        return true;
    }

    /// <summary>
    /// Applies a flown sortie to the career and closes the active contract. A met primary pays the
    /// fee plus the tunes' bonus per secondary; an unmet one pays nothing. Each plane takes its damage
    /// and kills, and a crashed plane comes back a wreck: every zone emptied, engine and guns damaged.
    /// Fired stock leaves the hold, and the sortie takes the tunes' days.
    /// </summary>
    public SortieOutcome CompleteSortie(SortieResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var contract = ActiveContract ?? throw new InvalidOperationException("no contract is active");
        int fee = result.PrimaryMet ? contract.Fee : 0;
        int bonus = result.PrimaryMet
            ? (int)Math.Round(contract.Fee * Tunes.SecondaryBonusShare * Math.Max(0, result.SecondariesMet), MidpointRounding.AwayFromZero)
            : 0;
        if (fee + bonus > 0)
        {
            Ledger.Earn(Day, LedgerCategory.ContractFee, fee + bonus, FormattableString.Invariant($"contract {contract.Id}"));
        }

        int rounds = 0;
        int rockets = 0;
        var wrecked = new List<int>();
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

        ActiveContract = null;
        AdvanceDays(Tunes.SortieDays);
        return new SortieOutcome(fee, bonus, rounds, rockets, wrecked);
    }

    /// <summary>Restores a saved career exactly; the store's seam.</summary>
    internal static CareerState Restore(string name, ulong seed, int day, Ledger ledger, IEnumerable<PlaneInstance> planes, Contract? active)
    {
        var state = new CareerState(name, seed, ledger) { Day = day, ActiveContract = active };
        state._planes.AddRange(planes);
        state.Recruits.Restock(seed, state.Week, state.Tunes);
        return state;
    }

    /// <summary>Restores a saved crew exactly; the store's seam.</summary>
    internal void RestoreCrew(IEnumerable<CrewMember> crew, int nextId)
    {
        _crew.AddRange(crew);
        NextCrewId = nextId;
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

    private void Payday()
    {
        Ledger.Charge(Day, LedgerCategory.Wages, WageBill);
        Ledger.Charge(Day, LedgerCategory.Upkeep, Tunes.WeeklyUpkeep);
        Ledger.ServiceDebt(Day, Tunes);
        Shelf.Restock(Seed, Week, Tunes);
        Recruits.Restock(Seed, Week, Tunes);
    }
}
