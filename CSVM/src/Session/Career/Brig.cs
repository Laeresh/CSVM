using System;
using System.Collections.Generic;

namespace CSVM.Session.Career;

/// <summary>What a captive was aboard its prize: the prize's captain, a pilot, or one of its crew.</summary>
public enum CaptiveRank
{
    Crew,
    Pilot,
}

/// <summary>
/// One prisoner in the brig, held for ransom at any port (phase 4, decision 4). Its name is pure in
/// <see cref="Seed"/> on a dice stream of its own, from the rolled aces' names file, so only the seed
/// is saved. The ransom is fixed at the capture: the rank's price in the tunes times the contract's
/// skulls, so a later tune does not move it. Recruit and release by choice are phase 5's. A captured rival
/// ace keeps its roster id, <see cref="Ace"/>, and its name, <see cref="AceName"/>.
/// </summary>
public sealed record Captive(ulong Seed, CaptiveRank Rank, int Ransom, int? Ace = null, string? AceName = null)
{
    /// <summary>The stream a captive's seed is drawn on, keyed by the day, the prize and the captive.</summary>
    public const string Stream = "captive";

    /// <summary>The stream its name is drawn on, keyed by its own seed.</summary>
    public const string NameStream = "captive-name";

    /// <summary>The name of a captive read with no names loaded.</summary>
    public const string Unnamed = "Prisoner";

    /// <summary>Captive <paramref name="index"/> of prize <paramref name="prize"/> taken on
    /// <paramref name="day"/>. The first of each prize is its captain, a pilot; the rest are crew.</summary>
    public static Captive Roll(ulong careerSeed, int day, int prize, int index, int threat, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        var rank = index == 0 ? CaptiveRank.Pilot : CaptiveRank.Crew;
        int price = rank == CaptiveRank.Pilot ? tunes.CaptivePilotRansom : tunes.CaptiveCrewRansom;
        return new Captive(CareerDice.For(careerSeed, Stream, day, prize, index).Next(0), rank, price * Math.Max(1, threat));
    }

    /// <summary>The captive's name, "'Nickname' Surname" as an ace's, or <see cref="Unnamed"/> with no names.
    /// A rival ace's is its roster name.</summary>
    public string Name(AceNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (AceName != null)
        {
            return AceName;
        }

        if (names.Nicknames.Count == 0 || names.Surnames.Count == 0)
        {
            return Unnamed;
        }

        var dice = CareerDice.For(Seed, NameStream);
        return $"'{names.Nicknames[dice.Range(0, 0, names.Nicknames.Count - 1)]}' {names.Surnames[dice.Range(1, 0, names.Surnames.Count - 1)]}";
    }
}

/// <summary>What the debrief shows of a sortie's captives: those the brig took, pilots first, and
/// those released past its capacity.</summary>
public sealed record CaptiveOutcome(IReadOnlyList<Captive> Held, IReadOnlyList<Captive> Released);
