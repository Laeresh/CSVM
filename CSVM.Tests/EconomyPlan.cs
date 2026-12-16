using System.Collections.Generic;
using System.Linq;
using CSVM.Session.Career;

namespace CSVM.Tests;

/// <summary>What <c>docs/career-pirate-economy.md</c> still plans, as numbers laid over the simulated career. A system can be
/// judged before the game has it. <see cref="Today"/> changes nothing.</summary>
public sealed record EconomyPlan
{
    public static readonly EconomyPlan Today = new();

    /// <summary>Whether the gang takes any commission before a tip, its best friend's first, as a privateer or a militia would.</summary>
    public bool Court { get; init; }

    /// <summary>Whether the gang works toward a letter of marque, taking a nation's commissions first. It signs the first one offered,
    /// keeps to its patron's ports and never attacks it.</summary>
    public bool Letter { get; init; }

    /// <summary>Whether the gang works toward militia service, taking commissions first. It signs the first one offered and flies its
    /// patron's work until the term's sorties are met.</summary>
    public bool Service { get; init; }

    /// <summary>Whether the gang starts as a Privateer, its letter signed.</summary>
    public bool Privateer { get; init; }

    /// <summary>The weekly maintenance of each plane, as a share of its whole value.</summary>
    public double PlaneUpkeep { get; init; }

    /// <summary>What each point of fame adds to the weekly wages, as a share of them.</summary>
    public double FameWages { get; init; }

    /// <summary>The weekly bills the plan adds, each under the note the report reads it by.</summary>
    public IEnumerable<(string Note, int Cost)> WeeklyBills(CareerState state)
    {
        yield return ("planes", (int)(PlaneUpkeep * state.Planes.Sum(p => p.WholeValue)));
        yield return ("fame", (int)(FameWages * state.Notoriety.Fame * state.Hands.WageBill));
    }
}
