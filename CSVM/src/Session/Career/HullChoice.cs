using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;

namespace CSVM.Session.Career;

/// <summary>
/// Which zeppelin class a career job's client or enemy slot flies, by the job's accepted roles, the contract seed and the
/// slot owner's nation. Pure in its inputs, so a co-op host and guest holding one contract pick the same class.
/// </summary>
public static class HullChoice
{
    /// <summary>The dice stream of the pick, keyed by the contract seed. Its own stream, so no other draw moves.</summary>
    public const string Stream = "zeppelin-class";

    // The board's threat roll, ContractBoard.Roll's [floor, 5] with a floor of at least 1.
    private const int MinThreat = 1;
    private const int MaxThreat = 5;

    // The warship roles from light to heavy. A threat band names one, and a role with no class falls along this ladder.
    private static readonly string[] Warships = { "Patrol", "Frigate", "Destroyer", "Battleship" };

    /// <summary>The roles a job's zeppelin slot accepts. A cargo raid takes Cargo, an escort and a client defence Cargo or Passenger.
    /// A zeppelin assault takes the warship of the contract's threat band. Any other job takes none.</summary>
    public static IReadOnlyList<string> RolesOf(JobType job, int threat) => job switch
    {
        JobType.CargoRaid => new[] { "Cargo" },
        JobType.Escort or JobType.ClientDefence => new[] { "Cargo", "Passenger" },

        // The threat range cut into four equal bands, light to heavy.
        JobType.ZeppelinAssault => new[] { Warships[Math.Clamp((threat - MinThreat) * Warships.Length / (MaxThreat - MinThreat), 0, Warships.Length - 1)] },
        _ => Array.Empty<string>(),
    };

    /// <summary>The class <paramref name="contract"/>'s slot flies, or null for the hull the slot borrows. The owner is the
    /// employer for a client and the target for an enemy hull. Its flag <paramref name="original"/> means the world has a hull of its own
    /// for the slot. That hull is one more candidate at a class's weight, and a cargo raid always keeps it. A role with no class
    /// falls to the nearest warship role that has one, the heavier first. Classes of the owner's nation are preferred where
    /// there are any.</summary>
    public static string? Choose(Contract contract, bool original, IEnumerable<ZeppelinClass> classes)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(classes);
        var roles = RolesOf(contract.Job, contract.Threat);
        if (roles.Count == 0 || (original && contract.Job == JobType.CargoRaid))
            return null;

        // Sorted by name, so the candidates stand in one order on every machine whatever order the folder lists them in.
        var all = classes.OrderBy(c => c.Name, StringComparer.Ordinal).ToList();
        var fitting = all.Where(c => roles.Any(r => Fits(c, r))).ToList();
        if (fitting.Count == 0 && roles.Count == 1 && Array.IndexOf(Warships, roles[0]) is int at and >= 0)
        {
            fitting = Enumerable.Range(1, Warships.Length).SelectMany(d => new[] { at + d, at - d })
                .Where(i => i >= 0 && i < Warships.Length).Select(i => all.Where(c => Fits(c, Warships[i])).ToList())
                .FirstOrDefault(found => found.Count > 0) ?? fitting;
        }

        string? owner = contract.Job == JobType.CargoRaid || contract.Job == JobType.ZeppelinAssault ? contract.TargetFaction : contract.EmployerFaction;
        var pool = fitting.Where(c => c.Nation == owner).ToList() is { Count: > 0 } national ? national : fitting;
        var candidates = pool.Select(c => (string?)c.Name).Concat(original ? new string?[] { null } : Array.Empty<string?>()).ToList();
        return candidates.Count == 0 ? null : candidates[CareerDice.For(contract.Seed, Stream).Range(0, 0, candidates.Count - 1)];
    }

    // A Luxury Passenger class serves as a Passenger.
    private static bool Fits(ZeppelinClass cls, string role) => cls.Role == role || (role == "Passenger" && cls.Role == "Luxury Passenger");
}
