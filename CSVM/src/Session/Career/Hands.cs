using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;

namespace CSVM.Session.Career;

/// <summary>
/// The gang's crew, owned by <see cref="CareerState"/> as <c>Hands</c>: the roster, wages and Articles, morale, hiring,
/// experience, injury and the traitors. It also answers the best fit skills other rules read. The Articles' pure rules are <see cref="Articles"/>'. The hub calls the day's, payday's,
/// trip's and sortie's steps (<see cref="Heal"/>, <see cref="WeighWeek"/>, <see cref="ArriveCrew"/>,
/// <see cref="WeighSortie"/>, <see cref="SettleTraitor"/>) in its own order.
/// </summary>
public sealed class Hands
{
    private readonly CareerState _career;
    private readonly List<CrewMember> _crew = new();

    internal Hands(CareerState career) => _career = career;

    /// <summary>The crew in enlistment order, the captain first.</summary>
    public IReadOnlyList<CrewMember> Crew => _crew;

    public CrewMember Captain => _crew.First(c => c.Role == CrewRole.Captain);

    /// <summary>The crew's names, which a rolled newcomer's given name and callsign keep clear of.</summary>
    public IReadOnlyCollection<string> Names => _crew.Select(c => c.Name).ToList();

    /// <summary>The id the next enlisted member takes; ids are never reused.</summary>
    public int NextCrewId { get; private set; }

    /// <summary>The weekly wages the Articles in force pay the crew (<see cref="Articles.WageOf"/>), which each payday charges.</summary>
    public int WageBill => _crew.Sum(c => Articles.WageOf(c, ArticlesMode, Tunes));

    /// <summary>What the crew was paid in shares and wages over the last <see cref="CrewTunes.SharesWeeks"/>, or fewer early on,
    /// as a part of its asking wages. A hire fee does not count. 1 before the first payday and with no crew.</summary>
    public double SharesAgainstWages
    {
        get
        {
            int weeks = Math.Min(Tunes.Crew.SharesWeeks, _career.Day / CareerTunes.DaysPerWeek);
            // shortcut: a fresh hire's wage counts for every week, keep each member's joining day if it bothers players.
            int asked = weeks * _crew.Sum(c => c.Wage);
            int since = _career.Day - (weeks * CareerTunes.DaysPerWeek);
            int paid = _career.Ledger.Entries.Where(e => e.Day > since && (e.Category == LedgerCategory.Shares
                || (e.Category == LedgerCategory.Wages && e.Note.Length == 0))).Sum(e => -e.Cash);
            return asked == 0 ? 1.0 : paid / (double)asked;
        }
    }

    /// <summary>The Articles in force, which this week's wages and shares are paid by; a new career's
    /// and an older save's are wages. The setter is the store's seam.</summary>
    public ArticlesMode ArticlesMode { get; internal set; }

    /// <summary>The Articles <see cref="SetArticles"/> signed for the coming week, in force from the
    /// next payday; null when none differ. The setter is the store's seam.</summary>
    public ArticlesMode? ArticlesSigned { get; internal set; }

    /// <summary>Days spent on a trip since the last payday; a payday after none raises morale for the
    /// week in port. The setter is the store's and the day loop's seam.</summary>
    public int DaysAway { get; internal set; }

    /// <summary>The rations left of an opened crate. The setter is the store's seam.</summary>
    public int Rations { get; internal set; }

    /// <summary>Every ration aboard, the crates' too (<see cref="CareerTunes.CrateRations"/>). A payday eats one for each of the crew.</summary>
    public int RationsAboard => Rations + Tunes.CrateRations.Sum(c => c.Rations * _career.Spoils.Crates.GetValueOrDefault(c.Goods));

    /// <summary>The members angry enough to join a mutiny (<see cref="Articles.Angry"/>), in crew order.</summary>
    public IReadOnlyList<CrewMember> AngryCrew => _crew.Where(c => Articles.Angry(c, Tunes)).ToList();

    /// <summary>Whether enough of the crew are angry at once for a mutiny: at least
    /// <see cref="CrewTunes.MutinyAngryShare"/> of the members past the captain, and at least
    /// <see cref="CrewTunes.MutinyMinAngry"/>. The career raises nothing on it; the mutiny event reads it.</summary>
    public bool MutinyBrewing
    {
        get
        {
            int angry = AngryCrew.Count;
            return angry >= Tunes.Crew.MutinyMinAngry && angry >= (_crew.Count - 1) * Tunes.Crew.MutinyAngryShare;
        }
    }

    /// <summary>Days until the hurt captain is fit to lead a sortie, 0 when fit (wingmen-market decision 7). No
    /// contract is flown before.</summary>
    public int CaptainDaysToFit => Captain.IsFit ? 0 : Math.Max(1, Captain.InjuryDaysLeft);

    /// <summary>Whether a fit mechanic is aboard. The queue's fixes are then billed in-house, and
    /// otherwise at the yard's price.</summary>
    public bool MechanicAboard => _crew.Any(c => c.Role == CrewRole.Mechanic && c.IsFit);

    /// <summary>Whether the crew quarters are full. A save over the cap keeps every member.</summary>
    public bool QuartersFull => _crew.Count >= _career.Zeppelin.CrewQuartersCap;

    /// <summary>The best fit gunner's skill, 0 without one; the base defence's gun deck aims by it.</summary>
    public int GunnerSkill => BestFitSkill(CrewRole.Gunner);

    /// <summary>The best fit navigator's skill, 0 without one.</summary>
    public int NavigatorSkill => BestFitSkill(CrewRole.Navigator);

    /// <summary>The navigator's factor on a trip's days, 1 without one; travel rounds the days and
    /// keeps at least one.</summary>
    public double NavigatorDaysFactor => 1 - (Tunes.Crew.NavigatorDaysCutPerSkill * NavigatorSkill);

    /// <summary>What the navigator takes off a trip's ambush chance, as a probability; 0 without one.</summary>
    public double NavigatorAmbushCut => Tunes.Crew.NavigatorAmbushCutPerSkill * NavigatorSkill;

    /// <summary>Whether a fit radio operator is aboard; without one the board reveals nothing.</summary>
    public bool RadioOperatorAboard => _crew.Any(c => c.Role == CrewRole.RadioOperator && c.IsFit);

    /// <summary>The best fit radio operator's skill, 0 without one.</summary>
    public int RadioOperatorSkill => BestFitSkill(CrewRole.RadioOperator);

    private CareerTunes Tunes => _career.Tunes;

    /// <summary>Adds <paramref name="member"/> to the crew under the next id and returns it.</summary>
    public CrewMember Enlist(CrewMember member)
    {
        ArgumentNullException.ThrowIfNull(member);
        if (member.Id >= 0 || (member.Role == CrewRole.Captain && _crew.Count > 0))
        {
            throw new InvalidOperationException($"{member.Name} cannot be enlisted");
        }

        member.Id = NextCrewId++;
        member.RollHidden(_career.Seed, Tunes);
        _crew.Add(member);
        _career.People.Meet(member.Person);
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
            _career.Workshop.DropGasCellsJob();
        }

        return true;
    }

    /// <summary>Signs <paramref name="mode"/> as the Articles. They take effect at the next payday, so
    /// a week's pay is never switched under it; on day 0, before any pay, at once.</summary>
    public void SetArticles(ArticlesMode mode)
    {
        if (_career.Day == 0)
        {
            ArticlesMode = mode;
        }

        ArticlesSigned = mode == ArticlesMode ? null : mode;
    }

    /// <summary>Hires <paramref name="candidate"/>, one of <see cref="Voyage.Recruits"/>' candidates, at once
    /// for <see cref="HireFee"/>; the wage runs from the next payday. Null when it is not on offer, the
    /// quarters are full, cash cannot cover the fee or the career is <see cref="CareerState.Finished"/>. A <see cref="PilotTraits.RivalAce"/> recruit is
    /// given a rival (<see cref="Rivals.Attach"/>).</summary>
    public CrewMember? Hire(CrewMember candidate)
    {
        var recruits = _career.Voyage.Recruits;
        if (candidate == null || _career.Finished || QuartersFull || !recruits.Candidates.Contains(candidate) || !_career.Ledger.CanAfford(HireFee(candidate)))
        {
            return null;
        }

        _career.Pay(LedgerCategory.Wages, HireFee(candidate), "hired " + candidate.Name);
        recruits.Take(candidate);
        return _career.Rivals.Attach(Enlist(candidate));
    }

    /// <summary>The one-off fee hiring <paramref name="candidate"/> costs: <see cref="CrewTunes.HireFeeWeeks"/>
    /// of its asking wage.</summary>
    public int HireFee(CrewMember candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return (int)Math.Round(candidate.Wage * Tunes.Crew.HireFeeWeeks, MidpointRounding.AwayFromZero);
    }

    /// <summary>The crew id of the wingman who turns on the captain in <paramref name="order"/>'s sortie, or null. It is the
    /// first traitor among its wingmen passing <see cref="CrewTunes.TraitorTurnChance"/> on the <c>"traitor-turn"</c> stream.
    /// The roll is keyed by the contract's seed and the member; a Legends order, with no contract, turns none.</summary>
    public int? Turncoat(SortieOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.Contract is not { } contract ? null : order.Seats.Skip(1).Where(s => s.Loan == null).Select(s => _crew.Find(c => c.Id == s.Pilot.Id))
            .FirstOrDefault(c => c is { Traitor: true }
                && CareerDice.For(_career.Seed, "traitor-turn", unchecked((long)contract.Seed), c.Id).Unit(0) < Tunes.Crew.TraitorTurnChance)?.Id;
    }

    /// <summary>
    /// Credits a flown sortie to its crew. <paramref name="pilotByPlane"/> maps a plane index to the
    /// id of its flier. That member adds the plane's sortie and kills, and a crash for each plane of theirs that went down. A pilot also banks the
    /// tunes' experience for both, crashed or not, and so does a captain who is <see cref="CrewMember.Settled"/>. A plane with no entry, or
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
            member.Crashes += report.Crashed ? 1 : 0;
            if (member.IsPilot || member.Settled)
            {
                member.Experience += (first ? Tunes.Crew.ExperiencePerSortie : 0) + (Tunes.Crew.ExperiencePerKill * report.Kills);
                member.LevelUp(Tunes);
            }
        }
    }

    /// <summary>Gives the captain their first <paramref name="stats"/>, in <see cref="PilotSkill"/> order, and the experience of the
    /// sorties and kills already flown. Only the first call counts, so changing the captain later moves nothing.</summary>
    public void SettleCaptain(IReadOnlyList<int> stats)
    {
        if (Captain is { Settled: false } captain)
        {
            captain.SetSkills(stats);
            captain.Experience = (captain.Sorties * Tunes.Crew.ExperiencePerSortie) + (captain.Kills * Tunes.Crew.ExperiencePerKill);
            captain.LevelUp(Tunes);
        }
    }

    /// <summary>Raises <paramref name="skill"/> of pilot <paramref name="id"/>, or of the captain, by one point, spending one of the
    /// stat points their levels gave. A pilot's asking wage rises by
    /// <see cref="CrewTunes.RaiseWageShare"/> of the step a recruit's wage takes for that point.
    /// Refused for the ground crew, a stat already at <see cref="CrewMember.MaxSkill"/>, or no point to spend.</summary>
    public bool RaiseSkill(int id, PilotSkill skill)
    {
        var pilot = _crew.Find(c => c.Id == id);
        if (pilot is not { IsGroundCrew: false, StatPoints: > 0 } || pilot[skill] >= CrewMember.MaxSkill)
        {
            return false;
        }

        int before = Tunes.Crew.WageFor(CrewRole.Pilot, Skills(pilot).Average());
        pilot.StatPoints--;
        pilot[skill]++;
        int step = pilot.IsPilot ? Tunes.Crew.WageFor(CrewRole.Pilot, Skills(pilot).Average()) - before : 0;
        pilot.Wage += (int)Math.Round(step * Tunes.Crew.RaiseWageShare, MidpointRounding.AwayFromZero);
        return true;

        static IEnumerable<int> Skills(CrewMember p) => Enum.GetValues<PilotSkill>().Select(s => p[s]);
    }

    /// <summary>What an injury draw <paramref name="roll"/> in [0, 1) comes to on the odds row the
    /// bail-out and a <paramref name="heavy"/> plane pick. A captain is killed only on <see cref="CrewTunes.CaptainMortal"/>
    /// tunes; otherwise that roll is badly hurt. <paramref name="share"/> scales the odds of every hurt (<see cref="PilotBonus.Injury"/>).
    /// Pure, so the session rolls it at the down (zeppelin-travel decision 15).</summary>
    internal static InjuryOutcome InjuryOf(double roll, bool bailed, bool heavy, bool captain, CareerTunes tunes, double share = 1)
    {
        roll /= share;
        var odds = (bailed, heavy) switch
        {
            (true, false) => tunes.Crew.BailedInjuryOdds,
            (true, true) => tunes.Crew.BailedHeavyInjuryOdds,
            (false, false) => tunes.Crew.RodeDownInjuryOdds,
            _ => tunes.Crew.RodeDownHeavyInjuryOdds,
        };
        var outcome = roll < odds.Killed ? InjuryOutcome.Killed
            : roll < odds.Killed + odds.BadlyHurt ? InjuryOutcome.BadlyHurt
            : roll < odds.Killed + odds.BadlyHurt + odds.Wounded ? InjuryOutcome.Wounded
            : InjuryOutcome.Unhurt;
        return outcome == InjuryOutcome.Killed && captain && !tunes.Crew.CaptainMortal ? InjuryOutcome.BadlyHurt : outcome;
    }

    /// <summary>Whether a plane that lost <paramref name="lost"/> armour units of its
    /// <paramref name="capacity"/> was shot to pieces (<see cref="CrewTunes.HeavyDamageShare"/>).</summary>
    internal static bool HeavyDamage(int lost, int capacity, CareerTunes tunes) =>
        lost > 0 && lost >= tunes.Crew.HeavyDamageShare * capacity;

    /// <summary>Restores a saved crew exactly; the store's seam.</summary>
    internal void RestoreCrew(IEnumerable<CrewMember> crew, int nextId)
    {
        _crew.AddRange(crew);
        NextCrewId = nextId;
    }

    /// <summary>The member with <paramref name="id"/>, or null for none on the crew or no id.</summary>
    internal CrewMember? Member(int? id) => _crew.Find(c => c.Id == id);

    /// <summary>Rolls the starting crew from the seed: the captain, one pilot per plane past the
    /// captain's, and the tunes' ground crew. A version 1 save, which had no crew, gets it on load.</summary>
    internal void EnlistStartingCrew()
    {
        int n = 0;
        CrewMember Roll(CrewRole role) => CrewMember.Roll(role, CareerDice.For(_career.Seed, "start-crew", n++), Tunes.Crew.StartingSkill, Tunes, taken: Names);
        Enlist(Roll(CrewRole.Captain));
        for (int i = 1; i < _career.Planes.Count; i++)
        {
            Enlist(Roll(CrewRole.Pilot));
        }

        foreach (var role in Tunes.Crew.StartingGroundCrew)
        {
            Enlist(Roll(role));
        }
    }

    /// <summary>Rolls the injury of crashed <paramref name="report"/>'s flier on the career's <c>injury</c>
    /// stream, keyed by the day and the plane, by <see cref="InjuryOf"/>. An outcome the report
    /// carries from the down stands. A killed pilot leaves the crew. A killed captain is badly hurt instead, except on
    /// <see cref="CrewTunes.CaptainMortal"/> tunes, where the death ends the career (<see cref="CareerState.CaptainKilled"/>).
    /// Null when no captain or pilot flew the plane.</summary>
    internal CrewInjury? RollInjury(PlaneReport report)
    {
        var member = report.Pilot is { } id ? _crew.Find(c => c.Id == id) : null;
        if (member == null || member.IsGroundCrew)
        {
            return null;
        }

        // shortcut: a loan (B14) names no gang plane, so its fallback roll reads no heavy damage; the flight rolls a loan's down with its build.
        bool heavy = report.Plane >= 0
            && HeavyDamage(report.ZoneDamage.Sum(), Enum.GetValues<ArmourZone>().Sum(_career.Planes[report.Plane].ZoneCapacity), Tunes);
        var dice = CareerDice.For(_career.Seed, "injury", _career.Day, report.Plane);
        // A roll the session made at the down stands; the days and the skill point are rolled here.
        var outcome = report.Injury ?? InjuryOf(dice.Unit(0), report.Bailed, heavy, member.Role == CrewRole.Captain, Tunes, report.InjuryShare);
        if (outcome == InjuryOutcome.Killed && member.Role == CrewRole.Captain)
        {
            if (!Tunes.Crew.CaptainMortal)
            {
                outcome = InjuryOutcome.BadlyHurt;
            }
            else
            {
                // The captain stays on the roll, so the finished career's pages still read them.
                (_career.Finished, _career.CaptainKilled) = (true, true);
                return new CrewInjury(member, outcome, 0, null);
            }
        }

        if (outcome == InjuryOutcome.Killed)
        {
            Dismiss(member.Id);
        }

        if (outcome is InjuryOutcome.Killed or InjuryOutcome.Unhurt)
        {
            return new CrewInjury(member, outcome, 0, null);
        }

        // The surgeon shortens the roll itself, so the debrief's days are the days out.
        var (min, max) = outcome == InjuryOutcome.Wounded ? Tunes.Crew.WoundedDays : Tunes.Crew.BadlyHurtDays;
        int surgeon = _crew.Where(c => c.Role == CrewRole.Surgeon).Select(c => c.Skill).DefaultIfEmpty(0).Max();
        int days = Math.Max(1, (int)Math.Round(dice.Range(1, min, max) * (1 - (Tunes.Crew.SurgeonCutPerSkill * surgeon)), MidpointRounding.AwayFromZero));
        member.Injury = outcome == InjuryOutcome.Wounded ? InjuryState.Wounded : InjuryState.BadlyHurt;
        member.InjuryDaysLeft = days;
        var rated = Enum.GetValues<PilotSkill>().Where(s => member.IsPilot && member[s] > 0).ToArray();
        if (outcome != InjuryOutcome.BadlyHurt || rated.Length == 0 || dice.Unit(2) >= Tunes.Crew.BadlyHurtSkillLossChance)
        {
            return new CrewInjury(member, outcome, days, null);
        }

        var skill = rated[dice.Range(3, 0, rated.Length - 1)];
        member[skill]--;
        return new CrewInjury(member, outcome, days, skill);
    }

    /// <summary>The crew's shares of a payment under the Articles in force, charged as one Shares line; the total paid.
    /// A sortie's pay and a salvage sale charge it.</summary>
    internal int PayShares(int amount, string note)
    {
        int total = (int)Math.Round(amount * _crew.Sum(c => Articles.ShareOf(c, ArticlesMode, Tunes)), MidpointRounding.AwayFromZero);
        _career.Ledger.Charge(_career.Day, LedgerCategory.Shares, total, "crew shares " + note);
        return Math.Max(0, total);
    }

    /// <summary>The day's healing: each hurt member a day nearer fit.</summary>
    internal void Heal()
    {
        foreach (var member in _crew.Where(c => c.InjuryDaysLeft > 0))
        {
            if (--member.InjuryDaysLeft == 0)
            {
                member.Injury = InjuryState.None;
            }
        }
    }

    /// <summary>Moves every member's morale but the captain's by <paramref name="delta"/> for <paramref name="cause"/>.</summary>
    internal void ShakeCrew(int delta, MoraleCause cause)
    {
        foreach (var member in _crew.Where(c => c.Role != CrewRole.Captain))
        {
            member.MoveMorale(delta, cause);
        }
    }

    /// <summary>The payday's morale: the wage met or not, shares against the wage, the week in port and the well-kept zeppelin. Then each
    /// member's traitor roll on the traitor stream by week and id, and the signed Articles take effect.</summary>
    internal void WeighWeek(bool wagesMet)
    {
        var zeppelin = _career.Zeppelin;
        int kept = (zeppelin.GasCellsWrecked ? 0 : Tunes.Crew.MoraleWellKept)
            + (Tunes.MoralePerQuartersLevel * (zeppelin.Level(ZeppelinModule.CrewQuarters) - 1));
        int rest = DaysAway == 0 ? Tunes.Crew.MoraleWeekInPort : 0;
        double shares = ArticlesMode == ArticlesMode.Shares ? SharesAgainstWages : 1.0;
        var (sharesMove, sharesCause) = shares < Tunes.Crew.SharesThinLine ? (-Tunes.Crew.MoraleThinShares, MoraleCause.ThinShares)
            : shares > Tunes.Crew.SharesRichLine ? (Tunes.Crew.MoraleRichShares, MoraleCause.RichShares) : (0, MoraleCause.Payday);
        foreach (var member in _crew.Where(c => c.Role != CrewRole.Captain))
        {
            int pay = Articles.WageOf(member, ArticlesMode, Tunes) == 0 ? 0 : wagesMet ? Tunes.Crew.MoralePayMet : -Tunes.Crew.MoraleUnpaid;
            member.MoveMorale(pay + sharesMove + rest + kept, pay < 0 ? MoraleCause.Unpaid : sharesCause);
            member.Traitor |= CareerDice.For(_career.Seed, "traitor", _career.Week, member.Id).Unit(0) < Articles.TraitorChance(member, Tunes);
        }

        DaysAway = 0;
        ArticlesMode = ArticlesSigned ?? ArticlesMode;
        ArticlesSigned = null;
    }

    /// <summary>The payday's meal: a ration for each of the crew, the captain too, out of the opened crate and then the hold's. What
    /// lacks is bought <paramref name="inPort"/> at the port's grain price, as a bill. Under way it costs everyone
    /// <see cref="CrewTunes.MoraleShortRations"/>.</summary>
    internal void Feed(bool inPort)
    {
        foreach (var (goods, rations) in Tunes.CrateRations)
        {
            while (Rations < _crew.Count && _career.Spoils.Crates.ContainsKey(goods))
            {
                _career.Spoils.StowCrates(goods, -1);
                Rations += rations;
            }
        }

        int lacking = Math.Max(0, _crew.Count - Rations);
        Rations = Math.Max(0, Rations - _crew.Count);
        if (inPort)
        {
            _career.Ledger.Charge(_career.Day, LedgerCategory.Provisions, _career.Market.RationsPrice(lacking), FormattableString.Invariant($"{lacking} rations"));
        }
        else if (lacking > 0)
        {
            ShakeCrew(-Tunes.Crew.MoraleShortRations, MoraleCause.ShortRations);
        }
    }

    /// <summary>A sortie's morale and the crew's shares of its pay. A met primary heartens everyone and a failed one costs them (G86).
    /// So does each wingman of <paramref name="injuries"/> shot down and alive, and a killed one costs more. A flown job against a
    /// Loyal hand's code costs them, and a share paid counts as pay met. A member's cause is the last of these moves to touch them.</summary>
    internal void WeighSortie(Contract contract, bool won, int pay, IReadOnlyList<CrewInjury> injuries)
    {
        ArgumentNullException.ThrowIfNull(injuries);
        if (PayShares(pay, FormattableString.Invariant($"of contract {contract.Id}")) > 0)
        {
            foreach (var member in _crew.Where(c => Articles.ShareOf(c, ArticlesMode, Tunes) > 0))
            {
                member.MoveMorale(Tunes.Crew.MoralePayMet, MoraleCause.Share);
            }
        }

        ShakeCrew(won ? Tunes.Crew.MoraleWin : -Tunes.Crew.MoraleFailed, won ? MoraleCause.Won : MoraleCause.Failed);
        var wingmen = injuries.Where(i => i.Member.Role != CrewRole.Captain).ToList();
        ShakeCrew(-Tunes.Crew.MoraleWingmanDown * wingmen.Count(i => i.Outcome != InjuryOutcome.Killed), MoraleCause.WingmanDown);
        ShakeCrew(-Tunes.Crew.MoraleDeath * wingmen.Count(i => i.Outcome == InjuryOutcome.Killed), MoraleCause.Killed);
        foreach (var member in _crew.Where(c => Articles.BreaksCode(c, contract.Job, Tunes)))
        {
            member.MoveMorale(-Tunes.Crew.MoraleCodeBroken, MoraleCause.CodeBroken);
        }
    }

    /// <summary>On arrival: a long trip costs morale, then whoever is below the leave line goes, a ledger note each.</summary>
    internal void ArriveCrew(int tripDays)
    {
        ShakeCrew(tripDays > Tunes.Crew.LongTripDays ? -Tunes.Crew.MoraleLongTrip : 0, MoraleCause.LongTrip);
        foreach (var member in _crew.Where(c => Articles.Leaves(c, Tunes)).ToList())
        {
            Dismiss(member.Id);
            _career.Ledger.Earn(_career.Day, LedgerCategory.Wages, 0, FormattableString.Invariant($"{member.Name} left the crew at {_career.Voyage.Moored.Name}"));
        }
    }

    /// <summary>Each traitor mechanic may damage a sound gun of a plane that can fly, unless the radio operator catches them.
    /// The roll is on the "sabotage" stream by the day, the contract and the member.</summary>
    internal void Sabotage(Contract contract)
    {
        foreach (var mechanic in _crew.Where(c => c.Traitor && c.Role == CrewRole.Mechanic))
        {
            var dice = CareerDice.For(_career.Seed, "sabotage", _career.Day, contract.Id, mechanic.Id);
            var guns = _career.Planes.Where(p => p.CanFly)
                .SelectMany(p => Enumerable.Range(0, CustomPlaneDef.GunSlots)
                    .Where(s => p.Build.Guns[s].Calibre != null && !p.DamagedParts.HasFlag(PlaneInstance.GunPart(s)))
                    .Select(s => (Plane: p, Slot: s)))
                .ToList();
            if (guns.Count == 0 || dice.Unit(0) >= Tunes.Crew.SabotageChance || Caught(mechanic, dice.Unit(1)))
            {
                continue;
            }

            var (plane, slot) = guns[dice.Range(2, 0, guns.Count - 1)];
            plane.DamagedParts |= PlaneInstance.GunPart(slot);
        }
    }

    /// <summary>Whether a traitor among the ground crew tips raiders off to this trip, unless the radio operator catches them.
    /// Each rolls on the "tipoff" stream by the day and the member.</summary>
    internal bool TippedOff()
    {
        bool tipped = false;
        foreach (var hand in _crew.Where(c => c.Traitor && c.IsGroundCrew))
        {
            var dice = CareerDice.For(_career.Seed, "tipoff", _career.Day, hand.Id);
            tipped |= dice.Unit(0) < Tunes.Crew.TipOffChance && !Caught(hand, dice.Unit(1));
        }

        return tipped;
    }

    /// <summary>The wingman who turned in flight leaves the crew. Shot down, the plane is already a wreck in the
    /// hangar: the traitor dies, or bailed out goes to the brig while it has room. Still up, they fly off with
    /// the plane, which leaves the gang, and join the paying rival's roster with a grudge.</summary>
    internal TraitorOutcome? SettleTraitor(SortieResult result, int threat)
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
            if (_career.Spoils.Captives.Count >= _career.Zeppelin.BrigCap)
            {
                return new TraitorOutcome(traitor, AceFate.Escaped);
            }

            ulong seed = CareerDice.For(_career.Seed, Captive.Stream, _career.Day, -2, id).Next(0);
            _career.Spoils.Imprison(new Captive(seed, CaptiveRank.Pilot, Tunes.CaptivePilotRansom * Math.Max(1, threat), AceName: traitor.Name, Faction: rival?.Faction, File: traitor.File,
                Hand: traitor.Person == null ? null : traitor.AsPrisoner(Tunes)));
            return new TraitorOutcome(traitor, AceFate.Captured);
        }

        var plane = _career.Planes[report.Plane];
        if (rival != null)
        {
            _career.Rivals.Join(traitor, rival.Faction, plane.Build.Airframe, Tunes);
        }

        _career.RemovePlane(plane);
        return new TraitorOutcome(traitor, AceFate.Escaped, rival?.Faction);
    }

    // The highest skill among the fit members of a ground role, 0 when none is aboard and fit.
    private int BestFitSkill(CrewRole role) =>
        _crew.Where(c => c.Role == role && c.IsFit).Select(c => c.Skill).DefaultIfEmpty(0).Max();

    // The best fit radio operator who is no traitor catches a traitor's act at RadioCatchPerSkill a skill point.
    // The act fails, and the captain answers A6's traitor-suspicion event over the culprit unless another event waits.
    private bool Caught(CrewMember traitor, double roll)
    {
        int skill = _crew.Where(c => c.Role == CrewRole.RadioOperator && c.IsFit && !c.Traitor).Select(c => c.Skill).DefaultIfEmpty(0).Max();
        if (roll >= skill * Tunes.Crew.RadioCatchPerSkill)
        {
            return false;
        }

        _career.Jobs.Raise(new PendingEvent(CareerEvents.TraitorSuspected, _career.Day, traitor.Id));
        return true;
    }

    // The rival who paid a traitor: the one bearing the deepest grudge, else one drawn by the member's id.
    private Rival? PayingRival(CrewMember traitor)
    {
        var rivals = _career.Rivals;
        return rivals.All.Where(r => r.Grudge > 0).OrderByDescending(r => r.Grudge).FirstOrDefault()
            ?? (rivals.All.Count == 0 ? null : rivals.All[CareerDice.For(_career.Seed, "traitor-rival", traitor.Id).Range(0, 0, rivals.All.Count - 1)]);
    }
}
