using System;
using System.Collections.Generic;
using System.Linq;

namespace CSVM.Session.Career;

/// <summary>
/// Puts the player's own people (<see cref="ModPeople"/>) into one career, each once. A port's recruit, a new rival ace or a
/// captive is one of them at <see cref="CrewTunes.ModPersonChance"/>, where one fits the place. The hand the
/// career rolled is made first and fills what the person's file leaves out. Every draw is on <see cref="Stream"/>, so none
/// of the career's own draws moves.
/// </summary>
public sealed class Casting
{
    /// <summary>The dice stream of a casting. Draw 0 is the chance, draw 1 the person, and later ones their hidden stats.</summary>
    public const string Stream = "mod-person";

    private readonly CareerState _career;
    private readonly SortedSet<string> _met = new(StringComparer.OrdinalIgnoreCase);

    internal Casting(CareerState career) => _career = career;

    /// <summary>The ids of the people who joined the crew, a roster or the brig, whatever became of them. None comes twice.</summary>
    public IReadOnlyCollection<string> Met => _met;

    /// <summary>The people to cast from, the launch's by default.</summary>
    public ModPeople Installed { get; internal set; } = ModPeople.Current;

    private CareerTunes Tunes => _career.Tunes;

    /// <summary>Notes that <paramref name="person"/> is in the career for good; null, a hand of the career's own, is nobody.</summary>
    internal void Meet(string? person)
    {
        if (person != null)
        {
            _met.Add(person);
        }
    }

    /// <summary>Casts this week's recruits over every port, after all of them restocked. The places that pass the chance
    /// choose in the order of their draw, so a small pack is not always found at the first ports.</summary>
    internal void CastRecruits()
    {
        var places = _career.Voyage.Ports
            .SelectMany(p => p.Recruits.Slots.Select((_, slot) => (p.Recruits, Slot: slot, Dice: CareerDice.For(p.Seed, Stream, _career.Week, slot))))
            .Where(p => p.Dice.Unit(0) < Tunes.Crew.ModPersonChance).OrderBy(p => p.Dice.Unit(0)).ToList();
        foreach (var (pool, slot, dice) in places)
        {
            var rolled = pool.Slots[slot];
            if (Pick(dice, PersonPlaces.Recruit, rolled.IsPilot) is { } person)
            {
                pool.Seat(slot, person.As(rolled, dice, Tunes));
            }
        }
    }

    /// <summary><paramref name="captive"/>, or a person of their kind, pilot or crew, taken in their place.</summary>
    internal Captive Cast(Captive captive)
    {
        var dice = CareerDice.For(captive.Seed, Stream);
        if (dice.Unit(0) >= Tunes.Crew.ModPersonChance || Pick(dice, PersonPlaces.Captive, captive.Rank == CaptiveRank.Pilot) is not { } person)
        {
            return captive;
        }

        Meet(person.Id);
        return captive with { Hand = person.As(captive.Recruit(null, AceNames.Shipped, Tunes), dice, Tunes) };
    }

    /// <summary><paramref name="ace"/>, new on its gang's roster, or a person who flies for that gang in its plane and livery.</summary>
    internal RosterAce Cast(RosterAce ace, CareerTunes tunes)
    {
        var dice = CareerDice.For(_career.Seed, Stream + "-ace", ace.Id);
        if (dice.Unit(0) >= tunes.Crew.ModPersonChance || Pick(dice, PersonPlaces.Ace, pilot: true, ace.Gang) is not { } person)
        {
            return ace;
        }

        Meet(person.Id);
        var pilot = person.As(ace.AsPilot(tunes), dice, tunes);

        // The mark of an ace who left a gang, which this one has not.
        pilot.Traits &= ~PilotTraits.RivalAce;
        return RosterAce.Of(pilot, ace.Id, ace.Gang, ace.Militia, ace.Airframe, tunes);
    }

    /// <summary>Puts <paramref name="person"/> first among the recruits on offer here, for <c>--person=</c>.</summary>
    internal void Offer(ModPerson person)
    {
        var dice = CareerDice.For(_career.Seed, Stream);
        var role = person.Job == CrewRole.Pilot ? CrewRole.Pilot : CrewRole.Mechanic;
        _career.Voyage.Recruits.Seat(0, person.As(CrewMember.Roll(role, dice, Tunes.RecruitSkill, Tunes), dice, Tunes));
    }

    /// <summary>Restores the saved <see cref="Met"/>; the store's seam.</summary>
    internal void Restore(IEnumerable<string> met) => _met.UnionWith(met);

    private ModPerson? Pick(CareerDice dice, PersonPlaces place, bool pilot, string? gang = null)
    {
        var fits = Installed.People.Where(p => p.Places.HasFlag(place) && (p.Job == CrewRole.Pilot) == pilot
            && (gang == null || p.Gang == null || p.Gang == gang) && !Here(p.Id)).ToList();
        return fits.Count == 0 ? null : fits[dice.Range(1, 0, fits.Count - 1)];
    }

    // Whether the person has been in the career or is on offer at some port.
    private bool Here(string id) =>
        _met.Contains(id) || _career.Voyage.Ports.Any(p => p.Recruits.Slots.Any(s => string.Equals(s.Person, id, StringComparison.OrdinalIgnoreCase)));
}
