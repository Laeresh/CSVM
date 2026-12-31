using System;
using System.Linq;

namespace CSVM.Session.Career;

/// <summary>
/// The gang's letter of marque, owned by <see cref="CareerState"/> as <c>Marque</c>. One nation, the <see cref="Patron"/>, pays for each
/// plane and hull of its enemies brought down, and calls attacks on them lawful. The gang signs one agreement at a time, so
/// <see cref="Patron"/> is also who it serves as militia (<see cref="Service"/>). The letter's prize court keeps a share of what is taken from them.
/// A nation that likes the gang offers the letter in its own ports. The letter ends when the gang attacks the patron, gives it back, or is disliked.
/// </summary>
public sealed class Marque
{
    private readonly CareerState _career;

    private string? _patron;

    internal Marque(CareerState career) => _career = career;

    /// <summary>Whom the gang's one agreement is with, a letter of marque or militia service, null for none. The setter signs a letter, and drops
    /// any service.</summary>
    public string? Patron
    {
        get => _patron;
        internal set
        {
            _patron = value;
            _career.Service.Drop();
        }
    }

    /// <summary>The nation whose letter the gang holds, null for none or under militia service.</summary>
    public string? Letter => _career.Service.TermEnds == null ? Patron : null;

    /// <summary>The day a faction last offered an agreement unasked, null before any. The setter is the store's seam.</summary>
    public int? OfferedOn { get; internal set; }

    /// <summary>What the patron pays for an enemy plane brought down, by its standing tier; 0 without a letter.</summary>
    public int PlaneBounty => Letter == null ? 0 : BountyOf(Letter);

    /// <summary>What the patron pays for an enemy zeppelin brought down; 0 without a letter.</summary>
    public int HullBounty => PlaneBounty * Tunes.Heat.MarqueHullPlanes;

    private CareerTunes Tunes => _career.Tunes;

    /// <summary>Whether <paramref name="faction"/> is an enemy or a rival nation of the patron's, so fair game under the letter.</summary>
    public bool Hunts(string? faction) => faction != null && faction != Letter && Factions.Shipped.Of(Letter) is { } patron
        && (patron.Enemies.Contains(faction) || patron.RivalNations?.Contains(faction) == true);

    /// <summary>Whether flying <paramref name="contract"/> attacks the patron, which ends the agreement.</summary>
    public bool Breaks(Contract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        return Patron != null && (contract.TargetFaction == Patron || (UniqueContracts.PresetOf(contract) is { } preset && UniqueContracts.TargetsOf(preset).Contains(Patron)));
    }

    /// <summary>The share of a tip's haul and of a captured zeppelin the prize court keeps on <paramref name="contract"/>: 0 but against the patron's enemies.</summary>
    public double CourtShare(Contract contract) => Hunts((contract ?? throw new ArgumentNullException(nameof(contract))).TargetFaction) ? Tunes.Heat.MarqueCourtShare : 0;

    /// <summary>The bounties a flown sortie earned, its primary met or not, for each enemy plane the gang downed. A met zeppelin
    /// assault pays for the hull too unless it was captured. A bounty hunter's plane pays none.</summary>
    public int Earned(Contract contract, SortieResult result)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(result);
        bool sunk = contract.Job == JobType.ZeppelinAssault && result.PrimaryMet && Hunts(contract.TargetFaction) && result.Prizes.All(p => p.Kind != PrizeKind.Zeppelin);
        return (result.EnemyDowns.Count(d => d.ByGang && !d.Hunter && Hunts(d.Faction ?? contract.TargetFaction)) * PlaneBounty) + (sunk ? HullBounty : 0);
    }

    /// <summary>Asks after an agreement with <paramref name="faction"/>: the patron's is offered back, and one that would sign offers its own
    /// (<see cref="Grants"/>, <see cref="Service.Hires"/>). The event waits for the answer. False, changing nothing, for any other faction or with an event waiting.</summary>
    public bool Ask(string faction)
    {
        if (_career.Finished || _career.Jobs.PendingEvent != null || _career.Legends.Running != null || (faction != Patron && !Grants(faction) && !_career.Service.Hires(faction)))
        {
            return false;
        }

        _career.Jobs.PendingEvent = Event(faction == Letter ? CareerEvents.LetterEnd : faction == Patron ? CareerEvents.ServiceEnd
            : Grants(faction) ? CareerEvents.LetterOffer : CareerEvents.ServiceOffer, faction);
        return true;
    }

    /// <summary>Whether <paramref name="nation"/> would grant a letter here: none is held, it owns the moored port, a lawless one too, and it likes the gang.</summary>
    public bool Grants(string nation) =>
        Patron == null && _career.Voyage.Moored.Nation == nation && _career.Standing.TierOf(nation, Tunes) > Standing.Neutral;

    /// <summary>The moored port's nation offering its letter unasked, as an event, or else the company that likes the gang best offering
    /// service. Null where neither would, or within <see cref="HeatTunes.MarqueOfferDays"/> of the last such offer.</summary>
    internal PendingEvent? Offer(EventTrigger trigger)
    {
        string nation = _career.Voyage.Moored.Nation;
        string? by = Grants(nation) ? nation : _career.Standing.All.Keys.Where(_career.Service.Hires).OrderByDescending(_career.Standing.Of).ThenBy(f => f, StringComparer.Ordinal).FirstOrDefault();
        if (trigger == EventTrigger.Trip || by == null || (OfferedOn is { } last && _career.Day - last < Tunes.Heat.MarqueOfferDays))
        {
            return null;
        }

        OfferedOn = _career.Day;
        return Event(by == nation ? CareerEvents.LetterOffer : CareerEvents.ServiceOffer, by);
    }

    /// <summary>Ends the agreement over a flown <paramref name="contract"/> that <see cref="Breaks"/> it, at <see cref="HeatTunes.MarqueBreachLoss"/> of the patron's standing.</summary>
    internal void Weigh(Contract contract)
    {
        if (Breaks(contract))
        {
            (string? patron, Patron) = (Patron, null);
            _career.Standing.Change(patron, -Tunes.Heat.MarqueBreachLoss);
        }
    }

    /// <summary>A moved standing with <paramref name="faction"/>: a patron that dislikes the gang ends the agreement.</summary>
    internal void Review(string faction)
    {
        if (faction == Patron && _career.Standing.TierOf(faction, Tunes) < Standing.Neutral)
        {
            Patron = null;
        }
    }

    private int BountyOf(string nation) => Tunes.Heat.MarquePlaneBounties[_career.Standing.TierOf(nation, Tunes)];

    private PendingEvent Event(string id, string nation) => new(id, _career.Day, Faction: nation, Price: BountyOf(nation));
}
