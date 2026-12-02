using System;
using HeatRules = CSVM.Session.Career.Heat;

namespace CSVM.Session.Career;

/// <summary>
/// The gang's heat and fame, owned by <see cref="CareerState"/> as <c>Notoriety</c>. It holds the two numbers,
/// the region and week a gain marks, the four lines' facts and the law fee. The rules are
/// <see cref="HeatRules"/>'s. The hub calls <see cref="PayTheLaw"/> from its day loop at payday and
/// <see cref="Weigh"/> from the sortie's completion, in its own order.
/// </summary>
public sealed class Notoriety
{
    private readonly CareerState _career;

    internal Notoriety(CareerState career) => _career = career;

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

    /// <summary>The day the bounty hunters pick the trail up again, 0 while they never lost it. The setter is the store's seam.</summary>
    public int HuntersQuietUntil { get; internal set; }

    /// <summary>Whether bounty hunters may come, in a sortie or as the trip event: <see cref="HuntersOut"/> and not off the trail.</summary>
    public bool HuntersOnTrail => HuntersOut && _career.Day >= HuntersQuietUntil;

    /// <summary>The days left before the bounty hunters pick the trail up again, 0 when they are on it or never lost it.</summary>
    public int HuntersQuietDays => Math.Max(0, HuntersQuietUntil - _career.Day);

    /// <summary>Whether lawful ports refuse mooring (<see cref="Voyage.TripQuote"/>), heat at <see cref="HeatRules.ClosedLine"/> or more.</summary>
    public bool PortsClosed => Heat >= HeatRules.ClosedLine;

    /// <summary>The region hunted while <see cref="PortsClosed"/>: <see cref="HeatRegion"/>, whose trips also roll
    /// <see cref="HeatRules.Hunted"/>. Null otherwise.</summary>
    public CareerRegion? HuntedRegion => PortsClosed ? HeatRegion : null;

    /// <summary>Whether the law's hunt is on, heat at <see cref="HeatRules.HuntLine"/>. Nothing here acts on it.</summary>
    public bool HuntOn => Heat >= HeatRules.HuntLine;

    /// <summary>The weekly fee the moored port charges to look away, 0 at a port not lawful or below
    /// <see cref="HeatRules.FeeLine"/>. A payday spent moored charges it under <see cref="LedgerCategory.LawFee"/>.</summary>
    public int LawFee => HeatRules.Lawful(_career.Voyage.Moored, Factions.Shipped) ? HeatRules.LawFee(Heat, _career.Tunes) : 0;

    /// <summary>The payday's heat. A lawful port moored at charges its fee on the week's heat, then a quiet
    /// week cools it. A trip's payday is spent away, so no port charges.</summary>
    internal void PayTheLaw(bool inPort)
    {
        if (inPort)
        {
            _career.Ledger.Charge(_career.Day, LedgerCategory.LawFee, LawFee, "the law looks away at " + _career.Voyage.Moored.Name);
        }

        Heat = HeatThisWeek ? Heat : Math.Max(0, Heat - _career.Tunes.HeatDecayPerWeek);
        HeatRegion = Heat > 0 ? HeatRegion : null;
        HeatThisWeek = false;
    }

    /// <summary>A flown contract's fame and its heat, kept within the scale. Only a gain marks the week and the region.
    /// The bounty hunters downed then take theirs off (<see cref="HeatRules.HunterRelief"/>), and hunters flown lose the trail.</summary>
    internal void Weigh(Contract contract, SortieResult result)
    {
        Fame += HeatRules.FameOf(contract, result, _career.Tunes);
        Add(Math.Max(0, HeatRules.GainOf(contract, result, _career.Tunes, Factions.Shipped)));
        Add(-HeatRules.HunterRelief(result, _career.Tunes));
        if (result.HuntersFlown > 0)
        {
            LoseTrail();
        }
    }

    /// <summary>The bounty hunters lose the gang's trail for <see cref="CareerTunes.HunterTrailDays"/>, drawn on the
    /// <c>"hunter-trail"</c> stream by the day, so no other roll moves.</summary>
    internal void LoseTrail()
    {
        var (min, max) = _career.Tunes.HunterTrailDays;
        HuntersQuietUntil = _career.Day + CareerDice.For(_career.Seed, "hunter-trail", _career.Day).Range(0, min, max);
    }

    /// <summary>Moves heat within the scale. A gain marks the week and the moored port's region; heat at 0 forgets the region.</summary>
    internal void Add(int delta)
    {
        if (delta == 0)
        {
            return;
        }

        Heat = Math.Clamp(Heat + delta, 0, HeatRules.Max);
        HeatRegion = delta > 0 ? _career.Voyage.Moored.Region : Heat > 0 ? HeatRegion : null;
        HeatThisWeek |= delta > 0;
    }
}
